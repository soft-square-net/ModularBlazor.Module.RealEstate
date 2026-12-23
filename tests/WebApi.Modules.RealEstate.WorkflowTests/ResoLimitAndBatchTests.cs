using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Modules.RealEstate.UseCases;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Reso;
using soft.square.net.WebApi.Modules.RealEstate.Web.Reso;

namespace soft.square.net.WebApi.Modules.RealEstate.WorkflowTests;

/// <summary>The RESO routes' per-client allowance and the <c>$batch</c> route, on a test server (Lookup and $metadata need no database).</summary>
public sealed class ResoLimitAndBatchTests : IAsyncDisposable
{
    private readonly List<WebApplication> _apps = [];

    private async Task<HttpClient> StartAsync(int perMinute, Mediator.ISender? sender = null, bool requireSignIn = false, IAccessScopes? access = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<ResoRateLimiter>();
        builder.Services.AddSingleton(sender ?? Substitute.For<Mediator.ISender>());
        builder.Services.AddSingleton(Options.Create(new RealEstateOptions { ResoRequestsPerMinute = perMinute, ResoRequireSignIn = requireSignIn }));
        if (access is not null) builder.Services.AddSingleton(access);
        var app = builder.Build();
        ResoEndpoints.Map(app.MapGroup("/reso"));
        await app.StartAsync();
        _apps.Add(app);
        return app.GetTestClient();
    }

    private static StringContent Batch(params string[] requests) =>
        new($$"""{"requests":[{{string.Join(',', requests)}}]}""", Encoding.UTF8, "application/json");

    private static string Get(string id, string url) => $$"""{"id":"{{id}}","method":"GET","url":"{{url}}"}""";

    [Fact]
    public async Task OverTheAllowanceTheAnswerIs429WithRetryAfterAndTheAllowanceIsPerClientAddressWindow()
    {
        var client = await StartAsync(perMinute: 3);

        for (var i = 0; i < 3; i++) (await client.GetAsync("/reso/Lookup")).StatusCode.ShouldBe(HttpStatusCode.OK);
        var refused = await client.GetAsync("/reso/Lookup");

        refused.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        refused.Headers.RetryAfter!.Delta!.Value.TotalSeconds.ShouldBeInRange(1, 60);
        (await refused.Content.ReadAsStringAsync()).ShouldContain("Too many requests");
    }

    [Fact]
    public async Task ZeroTurnsTheLimitOff()
    {
        var client = await StartAsync(perMinute: 0);
        for (var i = 0; i < 20; i++) (await client.GetAsync("/reso/Lookup")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ABatchRunsEachGetAndAnswersInOrderWithItsOwnStatus()
    {
        var client = await StartAsync(perMinute: 100);

        var response = await client.PostAsync("/reso/$batch", Batch(
            Get("a", "Lookup?$top=1"), Get("b", "$metadata"), Get("c", "Property('not-a-key')"), Get("d", "Owner"),
            """{"id":"e","method":"POST","url":"Lookup"}""", Get("f", "$batch")));
        var answers = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("responses").EnumerateArray().ToList();

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        answers.Select(a => a.GetProperty("id").GetString()).ShouldBe(["a", "b", "c", "d", "e", "f"]);
        answers.Select(a => a.GetProperty("status").GetInt32()).ShouldBe([200, 200, 404, 404, 405, 400]);
        answers[0].GetProperty("body").GetProperty("value").GetArrayLength().ShouldBe(1);
        answers[1].GetProperty("body").GetString()!.ShouldContain("EntityContainer");
    }

    [Fact]
    public async Task ABatchIsRefusedWhenEmptyTooBigOrNotJson()
    {
        var client = await StartAsync(perMinute: 100);

        (await client.PostAsync("/reso/$batch", Batch())).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var eleven = Enumerable.Range(1, ResoEndpoints.MaxBatchRequests + 1).Select(i => Get(i.ToString(), "Lookup")).ToArray();
        (await client.PostAsync("/reso/$batch", Batch(eleven))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await client.PostAsync("/reso/$batch", new StringContent("nope", Encoding.UTF8, "application/json"))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task EveryRequestInABatchCountsAgainstTheAllowance()
    {
        var client = await StartAsync(perMinute: 5);

        (await client.PostAsync("/reso/$batch", Batch(Get("1", "Lookup"), Get("2", "Lookup"), Get("3", "Lookup")))).StatusCode.ShouldBe(HttpStatusCode.OK); // 3 of 5
        (await client.PostAsync("/reso/$batch", Batch(Get("1", "Lookup"), Get("2", "Lookup"), Get("3", "Lookup")))).StatusCode.ShouldBe(HttpStatusCode.TooManyRequests); // 6 > 5
        (await client.GetAsync("/reso/Lookup")).StatusCode.ShouldBe(HttpStatusCode.OK); // the refused batch took nothing
    }

    [Fact]
    public async Task MemberAndOfficeAreInTheServiceDocumentAndRefuseWhatTheyDoNotRead()
    {
        var client = await StartAsync(perMinute: 100);

        (await client.GetStringAsync("/reso/")).ShouldContain("\"Member\"");
        (await client.GetStringAsync("/reso/")).ShouldContain("\"Office\"");
        (await client.GetAsync("/reso/Member?$filter=MemberKey%20eq%20'x'")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await client.GetAsync("/reso/Office?$select=OfficeName")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await client.GetAsync("/reso/Member?$top=abc")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await client.GetAsync("/reso/Member('not-a-key')")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await client.GetAsync("/reso/Office('x')?$select=OfficeName")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task MemberAnswersAPageWithTheCountAndNextLink()
    {
        var sender = Substitute.For<Mediator.ISender>();
        var record = new System.Text.Json.Nodes.JsonObject { ["MemberKey"] = "k", ["MemberFullName"] = "Mona" };
        sender.Send(Arg.Any<GetResoMembersQuery>(), Arg.Any<CancellationToken>())
            .Returns(new ValueTask<Ardalis.Result.Result<ResoPage>>(new ResoPage([record], 5, 1)));
        var client = await StartAsync(perMinute: 100, sender);

        var body = JsonDocument.Parse(await client.GetStringAsync("/reso/Member?$count=true")).RootElement;

        body.GetProperty("@odata.count").GetInt32().ShouldBe(5);
        body.GetProperty("value")[0].GetProperty("MemberFullName").GetString().ShouldBe("Mona");
        body.GetProperty("@odata.nextLink").GetString()!.ShouldContain("$skip=1");
    }

    private static IAccessScopes Caller(string? id, bool mayRead)
    {
        var access = Substitute.For<IAccessScopes>();
        access.UserId.Returns(id);
        access.HasPermissionAsync(RealEstatePermissions.Reso, Arg.Any<CancellationToken>()).Returns(mayRead);
        return access;
    }

    [Fact]
    public async Task WithSignInRequiredAnAnonymousCallerGets401AndOneWithoutTheRightGets403()
    {
        var anonymous = await StartAsync(100, requireSignIn: true, access: Caller(null, false));
        var refused = await anonymous.GetAsync("/reso/Lookup");
        refused.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        refused.Headers.WwwAuthenticate.ToString().ShouldContain("Bearer");
        (await anonymous.PostAsync("/reso/$batch", Batch(Get("1", "Lookup")))).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        var noRight = await StartAsync(100, requireSignIn: true, access: Caller("partner-1", false));
        (await noRight.GetAsync("/reso/Lookup")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task WithSignInRequiredAPartnerWithTheRightReadsAndTheAllowanceIsPerPartner()
    {
        var access = Caller("partner-1", true);
        var client = await StartAsync(2, requireSignIn: true, access: access);

        (await client.GetAsync("/reso/Lookup")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.GetAsync("/reso/Lookup")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.GetAsync("/reso/Lookup")).StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task WithoutTheSettingNobodyIsAskedToSignIn()
    {
        var client = await StartAsync(100, access: Caller(null, false));

        (await client.GetAsync("/reso/Lookup")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var app in _apps) await app.DisposeAsync();
    }
}
