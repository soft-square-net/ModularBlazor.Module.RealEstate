using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Import;

namespace soft.square.net.WebApi.Modules.RealEstate.UnitTests.Import;

/// <summary>The pull: sign-in, paging, and the limits that keep a source from taking the host anywhere it did not choose.</summary>
public sealed class ResoHttpSourceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly DateTimeOffset Since = new(2026, 12, 20, 8, 0, 0, TimeSpan.Zero);

    private sealed class Script(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<(HttpMethod Method, Uri Url, string? Auth, string? Tenant, string Body)> Seen { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Seen.Add((request.Method, request.RequestUri!, request.Headers.Authorization?.ToString(),
                request.Headers.TryGetValues("X-Tenant", out var t) ? t.Single() : null, request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct)));
            return answer(request);
        }
    }

    private static HttpResponseMessage Json(string json, HttpStatusCode code = HttpStatusCode.OK) =>
        new(code) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static ResoHttpSource Source(Script script, Action<ImportSourceOptions>? set = null, TimeProvider? clock = null)
    {
        var o = new ImportSourceOptions { BaseUrl = "https://mls.example/reso", Tenant = "acme", ListAgentUserId = "svc" };
        set?.Invoke(o);
        return new ResoHttpSource(new HttpClient(script), o, clock ?? new TestClock());
    }

    private static async Task<List<JsonObject>> PullAsync(ResoHttpSource source, DateTimeOffset? since = null)
    {
        var all = new List<JsonObject>();
        await foreach (var r in source.PullAsync(since, Ct)) all.Add(r);
        return all;
    }

    [Fact]
    public async Task ItAsksForWhatChangedOldestFirstAndFollowsTheNextLink()
    {
        var script = new Script(r => r.RequestUri!.Query.Contains("skip")
            ? Json("""{"value":[{"ListingKey":"c"}]}""")
            : Json("""{"value":[{"ListingKey":"a"},{"ListingKey":"b"}],"@odata.nextLink":"https://mls.example/reso/Property?$skip=2"}"""));

        var records = await PullAsync(Source(script), Since);

        records.Select(r => (string)r["ListingKey"]!).ShouldBe(["a", "b", "c"]);
        script.Seen.Count.ShouldBe(2);
        var first = Uri.UnescapeDataString(script.Seen[0].Url.Query);
        first.ShouldContain("$filter=ModificationTimestamp ge 2026-12-20T08:00:00Z");
        first.ShouldContain("$orderby=ModificationTimestamp");
        first.ShouldContain("$top=200");
        first.ShouldContain("$expand=Media");
    }

    [Fact]
    public async Task WithoutAWatermarkItAsksForEverything()
    {
        var script = new Script(_ => Json("""{"value":[]}"""));

        (await PullAsync(Source(script))).ShouldBeEmpty();

        script.Seen.Single().Url.Query.ShouldNotContain("filter");
    }

    [Fact]
    public async Task ItSignsInOnceAndSendsTheTokenAndTheTenantHeader()
    {
        var script = new Script(r => r.Method == HttpMethod.Post ? Json("""{"access_token":"tok-1","expires_in":3600}""") : Json("""{"value":[]}"""));
        var source = Source(script, o => { o.TokenUrl = "https://id.example/connect/token"; o.ClientId = "importer"; o.ClientSecret = "s3cret"; o.Scope = "api"; o.RemoteTenant = "agency-1"; });

        await PullAsync(source);
        await PullAsync(source);

        script.Seen.Count(s => s.Method == HttpMethod.Post).ShouldBe(1);   // the token is reused
        var login = script.Seen.First(s => s.Method == HttpMethod.Post);
        login.Body.ShouldContain("grant_type=client_credentials");
        login.Body.ShouldContain("scope=api");
        var read = script.Seen.First(s => s.Method == HttpMethod.Get);
        read.Auth.ShouldBe("Bearer tok-1");
        read.Tenant.ShouldBe("agency-1");
    }

    [Fact]
    public async Task ARevokedTokenIsReplacedOnceThenTheSourceIsGivenUp()
    {
        var tokens = 0;
        var script = new Script(r => r.Method == HttpMethod.Post
            ? Json($$"""{"access_token":"tok-{{++tokens}}","expires_in":3600}""")
            : r.Headers.Authorization!.Parameter == "tok-1" ? new HttpResponseMessage(HttpStatusCode.Unauthorized) : Json("""{"value":[{"ListingKey":"a"}]}"""));
        var source = Source(script, o => { o.TokenUrl = "https://id.example/token"; o.ClientId = "i"; o.ClientSecret = "s"; });

        (await PullAsync(source)).Count.ShouldBe(1);
        tokens.ShouldBe(2);

        var denied = Source(new Script(r => r.Method == HttpMethod.Post ? Json("""{"access_token":"x","expires_in":3600}""") : new HttpResponseMessage(HttpStatusCode.Unauthorized)),
            o => { o.TokenUrl = "https://id.example/token"; o.ClientId = "i"; o.ClientSecret = "s"; });
        (await Should.ThrowAsync<ImportSourceException>(() => PullAsync(denied))).Message.ShouldContain("401");
    }

    [Fact]
    public async Task AFailedSignInSaysSoWithoutTheSecretOrTheBody()
    {
        var source = Source(new Script(_ => Json("""{"error":"invalid_client","detail":"s3cret leaked"}""", HttpStatusCode.BadRequest)),
            o => { o.TokenUrl = "https://id.example/token"; o.ClientId = "i"; o.ClientSecret = "s3cret"; });

        var e = await Should.ThrowAsync<ImportSourceException>(() => PullAsync(source));

        e.Message.ShouldContain("400");
        e.Message.ShouldNotContain("s3cret");
    }

    [Theory]
    [InlineData("https://evil.example/reso/Property?$skip=1")]       // another host
    [InlineData("http://mls.example/reso/Property?$skip=1")]         // not https
    [InlineData("https://mls.example:8443/reso/Property?$skip=1")]   // another port
    [InlineData("https://mls.example/other/Property?$skip=1")]       // outside the service root
    public async Task ALinkToAnotherPlaceEndsThePull(string link)
    {
        var script = new Script(_ => Json($$"""{"value":[{"ListingKey":"a"}],"@odata.nextLink":"{{link}}"}"""));

        await Should.ThrowAsync<ImportSourceException>(() => PullAsync(Source(script)));

        script.Seen.Count.ShouldBe(1);
    }

    [Fact]
    public async Task ARelativeNextLinkIsReadAgainstTheServiceRoot()
    {
        var script = new Script(r => r.RequestUri!.Query.Contains("skip") ? Json("""{"value":[{"ListingKey":"b"}]}""")
            : Json("""{"value":[{"ListingKey":"a"}],"@odata.nextLink":"Property?$skip=1"}"""));

        (await PullAsync(Source(script))).Count.ShouldBe(2);
    }

    [Fact]
    public async Task ARedirectIsNotFollowed()
    {
        var script = new Script(_ => new HttpResponseMessage(HttpStatusCode.Redirect) { Headers = { Location = new Uri("https://evil.example/") } });

        (await Should.ThrowAsync<ImportSourceException>(() => PullAsync(Source(script)))).Message.ShouldContain("redirect");
        script.Seen.Count.ShouldBe(1);
    }

    [Fact]
    public async Task APageThatIsTooLargeOrNotJsonIsRefused()
    {
        var big = new string('x', ImportSourceOptions.MaxResponseBytes + 10);
        await Should.ThrowAsync<ImportSourceException>(() => PullAsync(Source(new Script(_ => Json($$"""{"value":[],"pad":"{{big}}"}""")))));
        await Should.ThrowAsync<ImportSourceException>(() => PullAsync(Source(new Script(_ => Json("<html>not json</html>")))));
        await Should.ThrowAsync<ImportSourceException>(() => PullAsync(Source(new Script(_ => Json("[1,2]")))));
        await Should.ThrowAsync<ImportSourceException>(() => PullAsync(Source(new Script(_ => Json("""{"nothing":1}""")))));
    }

    [Fact]
    public async Task AServerErrorIsReportedWithItsStatusOnly()
    {
        var e = await Should.ThrowAsync<ImportSourceException>(() => PullAsync(Source(new Script(_ => Json("internal secret trace", HttpStatusCode.InternalServerError)))));

        e.Message.ShouldContain("500");
        e.Message.ShouldNotContain("trace");
    }

    [Fact]
    public async Task ThePullStopsAtTheLimitOfPagesAndOfRecords()
    {
        var calls = 0;
        var endless = new Script(_ => { calls++; return Json("""{"value":[{"ListingKey":"a"}],"@odata.nextLink":"Property?$skip=1"}"""); });
        (await PullAsync(Source(endless))).Count.ShouldBe(ImportSourceOptions.MaxPages);
        calls.ShouldBe(ImportSourceOptions.MaxPages);

        var items = string.Join(',', Enumerable.Repeat("""{"ListingKey":"a"}""", 3000));
        var fat = new Script(_ => Json($$"""{"value":[{{items}}],"@odata.nextLink":"Property?$skip=1"}"""));
        (await PullAsync(Source(fat))).Count.ShouldBe(ImportSourceOptions.MaxListingsPerRun);
    }
}

/// <summary>The full pass and the single-record read.</summary>
public sealed class ResoHttpSourceKeysTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Script(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<Uri> Seen { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Seen.Add(request.RequestUri!);
            return Task.FromResult(answer(request));
        }
    }

    private static HttpResponseMessage Json(string json) => new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static ResoHttpSource Source(Script script) =>
        new(new HttpClient(script), new ImportSourceOptions { BaseUrl = "https://mls.example/reso", Tenant = "acme", ListAgentUserId = "svc" }, new TestClock());

    private static async Task<List<string>> KeysAsync(ResoHttpSource source)
    {
        var all = new List<string>();
        await foreach (var k in source.PullKeysAsync(Ct)) all.Add(k);
        return all;
    }

    [Fact]
    public async Task TheKeysAreReadWithSelectAcrossPages()
    {
        var script = new Script(r => r.RequestUri!.Query.Contains("skip") ? Json("""{"value":[{"ListingKey":"c"}]}""")
            : Json("""{"value":[{"ListingKey":"a"},{"ListingKey":"b"}],"@odata.nextLink":"Property?$skip=2"}"""));

        (await KeysAsync(Source(script))).ShouldBe(["a", "b", "c"]);

        Uri.UnescapeDataString(script.Seen[0].Query).ShouldContain("$select=ListingKey");
    }

    [Fact]
    public async Task AKeyListThatWouldBeCutShortFailsInsteadOfBeingPartial()
    {
        var endless = new Script(_ => Json("""{"value":[{"ListingKey":"a"}],"@odata.nextLink":"Property?$skip=1"}"""));
        (await Should.ThrowAsync<ImportSourceException>(() => KeysAsync(Source(endless)))).Message.ShouldContain("nothing is taken down");

        var items = string.Join(',', Enumerable.Repeat("""{"ListingKey":"a"}""", 3000));
        var fat = new Script(_ => Json($$"""{"value":[{{items}}],"@odata.nextLink":"Property?$skip=1"}"""));
        await Should.ThrowAsync<ImportSourceException>(() => KeysAsync(Source(fat)));
    }

    [Fact]
    public async Task OneRecordIsAskedForByItsKeyWithItsMediaAndTheQuoteIsEscaped()
    {
        var script = new Script(_ => Json("""{"value":[{"ListingKey":"it's"}]}"""));

        var record = await Source(script).GetAsync("it's", Ct);

        ((string)record!["ListingKey"]!).ShouldBe("it's");
        var query = Uri.UnescapeDataString(script.Seen.Single().Query);
        query.ShouldContain("$filter=ListingKey eq 'it''s'");
        query.ShouldContain("$expand=Media");
        (await Source(new Script(_ => Json("""{"value":[]}"""))).GetAsync("x", Ct)).ShouldBeNull();
    }
}
