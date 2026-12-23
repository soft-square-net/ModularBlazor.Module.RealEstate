using System.Net;
using System.Text;
using Microsoft.Extensions.Localization;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.MudTail;
using soft.square.net.ModularBlazor.Abstractions.Shell;
using soft.square.net.ModularBlazor.Abstractions.Users;
using soft.square.net.Share.All.Localization;

namespace soft.square.net.Module.RealEstate.Tests;

/// <summary>What every component test registers: the module's texts through the platform's own localizer, a fake API.</summary>
public abstract class RealEstateTestContext : BunitContext
{
    protected FakeApi Api { get; } = new();

    /// <summary>The host's dialogs: a test says what the picker answers.</summary>
    protected IModuleDialogs Dialogs { get; } = Substitute.For<IModuleDialogs>();

    protected RealEstateTestContext()
    {
        // The host's localizer: each assembly's embedded i18n/{culture}.json, keys are the English texts.
        Services.AddSingleton<IStringLocalizerFactory>(new EmbeddedJsonStringLocalizerFactory());
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(Api) { BaseAddress = new Uri("http://localhost/") });
        Services.AddSingleton(factory);
        Services.AddScoped<MudTailRuntime>();
        Services.AddSingleton(Dialogs);
        // The host's people services (names of user ids, the user field's search): two people the fake knows.
        Services.AddSingleton<IUserNameService>(new FakeUserNames());
        var people = Substitute.For<IUserSearchService>();
        people.ResolveAsync(Arg.Any<IEnumerable<string?>>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlyDictionary<string, UserItem>)call.Arg<IEnumerable<string?>>().OfType<string>().Where(FakeUserNames.People.ContainsKey).Distinct()
                .ToDictionary(id => id, id => new UserItem(id, FakeUserNames.People[id])));
        people.SearchAsync(Arg.Any<string?>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(new UserSearchResult([], false, false));
        Services.AddSingleton(people);
        JSInterop.Mode = JSRuntimeMode.Loose;
        ComponentFactories.AddStub<PageHeader>();
        ComponentFactories.AddStub<UserField>(); // the host's user picker: its own tests are the platform's
    }

    /// <summary>Runs <paramref name="test"/> with the UI in <paramref name="culture"/>, as a user who chose that language.</summary>
    protected static void InCulture(string culture, Action test)
    {
        var before = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(culture);
            test();
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }
}

/// <summary>The host's names of user ids, for two people.</summary>
public sealed class FakeUserNames : IUserNameService
{
    public static readonly IReadOnlyDictionary<string, string> People = new Dictionary<string, string> { ["user-1"] = "Mona Agent", ["user-2"] = "Omar Agent" };

    public Task<IReadOnlyDictionary<string, string>> ResolveAsync(IEnumerable<string?> userIds, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyDictionary<string, string>>(userIds.OfType<string>().Where(People.ContainsKey).Distinct().ToDictionary(id => id, id => People[id]));
}

/// <summary>The module's API: two listings, answered from memory; every call is recorded.</summary>
public sealed class FakeApi : HttpMessageHandler
{
    public List<(string Method, string Path)> Calls { get; } = [];

    /// <summary>The bodies of the PUT and POST calls, in order.</summary>
    public List<string> Bodies { get; } = [];

    private const string Detail = """
        { "id": 2, "listingKey": "6f1c0f5e-3f43-4a37-9a35-2d8d1c6c9b01", "status": 3, "title": "شقة للبيع في التجمع", "purpose": 0, "propertyType": "Residential",
          "listPrice": 2500000, "currency": "EGP", "country": "EG", "city": "القاهرة", "latitude": 30.0131, "longitude": 31.4381,
          "listAgentKey": "agent-1", "createdAt": "2026-12-01T09:00:00Z", "modificationTimestamp": "2026-12-01T09:00:00Z", "version": 2,
          "priceHistory": [], "nextStatuses": [],
          "media": [ { "kind": 0, "url": "https://cdn.example/1.jpg", "assetId": "f1", "caption": "Living room", "sortOrder": 0 },
                     { "kind": 1, "url": "https://cdn.example/plan.png", "assetId": null, "caption": null, "sortOrder": 1 } ] }
        """;

    private const string Listings = """
        { "items": [
            { "id": 2, "listingKey": "6f1c0f5e-3f43-4a37-9a35-2d8d1c6c9b01", "status": 3, "title": "شقة للبيع في التجمع", "purpose": 0, "propertyType": "Residential", "propertySubType": "Apartment",
              "listPrice": 2500000, "currency": "EGP", "bedroomsTotal": 3, "bathroomsTotalInteger": 2, "livingArea": 180, "country": "EG", "city": "القاهرة",
              "modificationTimestamp": "2026-12-01T09:00:00Z", "version": 2 },
            { "id": 1, "listingKey": "0d6e3a52-8f4c-4b0e-bc5b-0c1f5d7a4a02", "status": 0, "title": "Villa in Sheikh Zayed", "purpose": 1, "propertyType": "Residential", "propertySubType": "Villa",
              "listPrice": 45000, "currency": "EGP", "bedroomsTotal": 5, "bathroomsTotalInteger": 4, "livingArea": 420, "country": "EG", "city": "Giza",
              "modificationTimestamp": "2026-11-30T09:00:00Z", "version": 0 }
          ], "page": 1, "pageSize": 20, "total": 2 }
        """;

    private const string LeadJson = """
        { "id": 5, "listingId": 2, "agentKey": "agent-1", "status": 0, "name": "منى أحمد", "phone": "+201001234567", "email": null, "message": "هل الشقة متاحة؟",
          "consentText": "أوافق على حفظ بياناتي", "language": "ar", "consentAt": "2026-12-20T09:00:00Z", "note": null,
          "createdAt": "2026-12-20T09:00:00Z", "updatedAt": "2026-12-20T09:00:00Z", "expiresAt": "2028-12-20T09:00:00Z", "version": 0 }
        """;

    /// <summary>A lead that was passed on to an agency and whose contact details were erased after the agency accepted it.</summary>
    private const string ForwardedLeadJson = """
        { "id": 6, "listingId": 2, "agentKey": "agent-1", "status": 0, "name": "", "phone": null, "email": null, "message": null,
          "consentText": "أوافق على أن يرسل هذا الموقع بياناتي إلى وكالة", "language": "ar", "consentAt": "2026-12-20T09:00:00Z", "note": null,
          "createdAt": "2026-12-20T09:00:00Z", "updatedAt": "2026-12-20T09:05:00Z", "expiresAt": "2028-12-20T09:00:00Z", "version": 2,
          "sourceName": "agency:cairo", "forwardStatus": 2, "forwardAttempts": 1, "forwardedAt": "2026-12-20T09:05:00Z", "forwardError": null, "erasedAt": "2026-12-20T09:05:00Z" }
        """;

    /// <summary>A lead the agency refused: it keeps its contact details and can be tried again.</summary>
    private const string FailedLeadJson = """
        { "id": 7, "listingId": 2, "agentKey": "agent-1", "status": 0, "name": "منى أحمد", "phone": "+201001234567", "email": null, "message": "هل الشقة متاحة؟",
          "consentText": "أوافق", "language": "ar", "consentAt": "2026-12-20T09:00:00Z", "note": null,
          "createdAt": "2026-12-20T09:00:00Z", "updatedAt": "2026-12-20T09:00:00Z", "expiresAt": "2028-12-20T09:00:00Z", "version": 3,
          "sourceName": "agency:cairo", "forwardStatus": 3, "forwardAttempts": 1, "forwardedAt": null, "forwardError": "The agency no longer lists this property.", "erasedAt": null }
        """;

    /// <summary>When true the fake says the signed-in user has agreed to be listed as an agent.</summary>
    public bool AgentListed { get; set; }

    private const string AgentJson = """
        { "memberKey": "3f2b6a54-5c1e-4a55-9d0f-0a1b2c3d4e5f", "displayName": "منى أحمد", "officeUnitId": "11111111-1111-1111-1111-111111111111", "officeName": "فرع القاهرة",
          "consentText": "أوافق على ظهور اسمي ووكالتي كوكيل", "consentAt": "2026-12-20T09:00:00Z", "version": 0 }
        """;

    private const string OpenHouseJson = """
        [ { "id": 7, "listingId": 2, "openHouseKey": "9a8b7c6d-5e4f-4a3b-8c2d-1e0f9a8b7c6d", "startsAt": "2027-01-15T10:00:00Z", "endsAt": "2027-01-15T13:00:00Z", "remarks": "Bring ID" } ]
        """;

    /// <summary>When true the fake answers Organization's local unit list (a branch with a team below it, and a unit outside the tenant).</summary>
    public bool OrganizationInstalled { get; set; }

    private const string Units = """
        [ { "id": "00000000-0000-0000-0000-000000000009", "orgId": "00000000-0000-0000-0000-000000000001", "parentId": null, "typeKey": "org", "path": "/00000000000000000000000000000009", "nameEn": "Group", "nameAr": "المجموعة", "tags": [], "inTenant": false, "version": 1 },
          { "id": "11111111-1111-1111-1111-111111111111", "orgId": "00000000-0000-0000-0000-000000000001", "parentId": null, "typeKey": "branch", "path": "/11111111111111111111111111111111", "nameEn": "Cairo branch", "nameAr": "فرع القاهرة", "tags": [], "inTenant": true, "version": 1 },
          { "id": "22222222-2222-2222-2222-222222222222", "orgId": "00000000-0000-0000-0000-000000000001", "parentId": "11111111-1111-1111-1111-111111111111", "typeKey": "team", "path": "/11111111111111111111111111111111/22222222222222222222222222222222", "nameEn": "Sales team", "nameAr": "فريق المبيعات", "tags": [], "inTenant": true, "version": 1 } ]
        """;

    private const string ImportJson = """
        { "sources": [
          { "name": "nile-mls", "enabled": true, "host": "mls.example", "intervalHours": 6, "settingsProblem": null,
            "lastRunAt": "2026-12-23T08:00:00Z", "created": 3, "updated": 2, "skipped": 1, "expired": 4, "skipReasons": ["abc: no PropertyType"],
            "lastError": "The source answered HTTP 503.", "watermark": "2026-12-22T09:00:00Z", "lastFullPassAt": "2026-12-20T08:00:00Z",
            "failures": 1, "backoffUntil": "2026-12-23T09:00:00Z", "running": false, "listings": 40, "takenDown": 5 },
          { "name": "old", "enabled": false, "host": "old.example", "intervalHours": 6, "settingsProblem": null, "lastRunAt": null, "created": 0, "updated": 0,
            "skipped": 0, "expired": 0, "skipReasons": [], "lastError": null, "watermark": null, "lastFullPassAt": null, "failures": 0, "backoffUntil": null,
            "running": false, "listings": 0, "takenDown": 0 } ] }
        """;

    private const string AgenciesJson = """
        [ { "id": 1, "slug": "cairo-homes", "nameAr": "بيوت القاهرة", "nameEn": "Cairo Homes", "phone": null, "website": null, "baseUrl": "https://feed.agency.example/reso",
            "remoteTenant": null, "tokenUrl": "https://id.agency.example/token", "clientId": "portal", "hasSecret": true, "scope": null, "listAgentUserId": "svc", "defaultCurrency": "EGP",
            "intervalMinutes": 60, "enabled": true, "takeDownPending": false, "agreementVersion": "2026-12-1", "agreementBy": "staff-1", "agreementAt": "2026-12-23T08:00:00Z",
            "agreementCurrent": true, "problem": null, "deleted": false, "lastRunAt": "2026-12-23T08:30:00Z", "created": 3, "updated": 1, "skipped": 0, "expired": 0, "lastError": null,
            "backoffUntil": null, "listings": 12, "takenDown": 2, "version": 4 },
          { "id": 2, "slug": "nile-estates", "nameAr": "عقارات النيل", "nameEn": "Nile Estates", "phone": null, "website": null, "baseUrl": "https://nile.agency.example/reso",
            "remoteTenant": null, "tokenUrl": null, "clientId": null, "hasSecret": false, "scope": null, "listAgentUserId": "svc", "defaultCurrency": "EGP",
            "intervalMinutes": 30, "enabled": false, "takeDownPending": false, "agreementVersion": null, "agreementBy": null, "agreementAt": null,
            "agreementCurrent": false, "problem": "The agency's address is not on this host's list of allowed hosts (RealEstate:Import:AllowedHosts).", "deleted": false,
            "lastRunAt": null, "created": 0, "updated": 0, "skipped": 0, "expired": 0, "lastError": null, "backoffUntil": null, "listings": 0, "takenDown": 0, "version": 1 } ]
        """;

    private const string DuplicatesJson = """
        [ { "items": [
            { "id": 11, "listingKey": "0d6e3a52-8f4c-4b0e-bc5b-0c1f5d7a4a11", "title": "شقة في التجمع", "agency": "cairo-homes", "price": 2000000, "currency": "EGP", "area": 120, "city": "Cairo", "latitude": null, "longitude": null, "hidden": false, "hiddenNote": null, "version": 2 },
            { "id": 12, "listingKey": "0d6e3a52-8f4c-4b0e-bc5b-0c1f5d7a4a12", "title": "Flat in New Cairo", "agency": "nile-estates", "price": 2050000, "currency": "EGP", "area": 121, "city": "Cairo", "latitude": null, "longitude": null, "hidden": true, "hiddenNote": "Duplicate", "version": 5 } ] } ]
        """;

    private const string Places = """
        [ { "id": 1, "kind": 0, "parentId": null, "code": "cairo", "nameAr": "القاهرة", "nameEn": "Cairo", "version": 0 },
          { "id": 2, "kind": 1, "parentId": 1, "code": "new-cairo", "nameAr": "القاهرة الجديدة", "nameEn": "New Cairo", "version": 0 } ]
        """;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.PathAndQuery;
        Calls.Add((request.Method.Method, path));
        if (request.Content is not null) Bodies.Add(request.Content.ReadAsStringAsync(cancellationToken).GetAwaiter().GetResult());
        var answer = path == "/api/realestate/portal/duplicates" ? Json(DuplicatesJson)
            : path == "/api/realestate/portal/listings/11/hidden" && request.Method == HttpMethod.Post ? Json("{ \"id\": 11, \"listingKey\": \"0d6e3a52-8f4c-4b0e-bc5b-0c1f5d7a4a11\", \"title\": \"x\", \"agency\": \"cairo-homes\", \"price\": 1, \"currency\": \"EGP\", \"area\": 1, \"city\": \"Cairo\", \"latitude\": null, \"longitude\": null, \"hidden\": true, \"hiddenNote\": null, \"version\": 3 }")
            : path.StartsWith("/api/realestate/listings?", StringComparison.Ordinal)
            ? Json(Listings)
            : path.StartsWith("/api/realestate/leads/mine?", StringComparison.Ordinal) ? Json("{ \"items\": [" + LeadJson + "], \"page\": 1, \"pageSize\": 20, \"total\": 1 }")
            : path.StartsWith("/api/realestate/leads?", StringComparison.Ordinal) ? Json("{ \"items\": [" + LeadJson + "], \"page\": 1, \"pageSize\": 20, \"total\": 1 }")
            : path == "/api/realestate/leads/5" && request.Method == HttpMethod.Get ? Json(LeadJson)
            : (path == "/api/realestate/leads/5/take?version=0" || path == "/api/realestate/leads/5/assign") && request.Method == HttpMethod.Post ? Json(LeadJson.Replace("\"note\": null,", "\"note\": null, \"assignedUserId\": \"user-1\", \"assignedBy\": \"boss-1\", \"assignedAt\": \"2026-12-24T09:00:00Z\",").Replace("\"version\": 0", "\"version\": 1"))
            : path == "/api/realestate/leads/6" && request.Method == HttpMethod.Get ? Json(ForwardedLeadJson)
            : path == "/api/realestate/leads/7" && request.Method == HttpMethod.Get ? Json(FailedLeadJson)
            : path == "/api/realestate/leads/7/forward?version=3" && request.Method == HttpMethod.Post ? Json(FailedLeadJson.Replace("\"forwardStatus\": 3", "\"forwardStatus\": 1").Replace("\"forwardAttempts\": 1", "\"forwardAttempts\": 0").Replace("\"forwardError\": \"The agency no longer lists this property.\"", "\"forwardError\": null").Replace("\"version\": 3", "\"version\": 4"))
            : path == "/api/realestate/leads/5" && request.Method == HttpMethod.Put ? Json(LeadJson.Replace("\"status\": 0", "\"status\": 1").Replace("\"version\": 0", "\"version\": 1"))
            : path == "/api/realestate/leads/5?version=0" && request.Method == HttpMethod.Delete ? new HttpResponseMessage(HttpStatusCode.NoContent)
            : path is "/api/realestate/listings/2" or "/api/realestate/listings/2/media" ? Json(Detail)
            : path == "/api/realestate/listings/2/featured" && request.Method == HttpMethod.Put
                ? Json(Detail.Replace("\"version\": 2", "\"version\": 3").Replace("\"priceHistory\"", "\"isFeatured\": true, \"isSponsored\": true, \"featuredUntil\": \"2027-01-20T09:00:00Z\", \"priceHistory\""))
            : path == "/api/realestate/listings/2/unit" && request.Method == HttpMethod.Put
                ? Json(Detail.Replace("\"version\": 2", "\"version\": 3").Replace("\"priceHistory\"", "\"unitId\": \"22222222-2222-2222-2222-222222222222\", \"unitPath\": \"/11111111111111111111111111111111/22222222222222222222222222222222\", \"priceHistory\""))
            : path == "/api/realestate/agent-profile" && request.Method == HttpMethod.Get
                ? (AgentListed ? Json(AgentJson) : new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("{ \"detail\": \"You have not agreed to be listed.\" }", Encoding.UTF8, "application/json") })
            : path.StartsWith("/api/realestate/agent-profile/consent", StringComparison.Ordinal) ? Json("{ \"language\": \"" + (path.EndsWith("=ar", StringComparison.Ordinal) ? "ar" : "en") + "\", \"text\": \"" + (path.EndsWith("=ar", StringComparison.Ordinal) ? "أوافق على ظهور اسمي ووكالتي كوكيل" : "I agree to show my name and agency as an agent") + "\" }")
            : path == "/api/realestate/agent-profile" && request.Method == HttpMethod.Put ? Json(AgentJson)
            : path == "/api/realestate/agent-profile" && request.Method == HttpMethod.Delete ? new HttpResponseMessage(HttpStatusCode.NoContent)
            : path == "/api/realestate/listings/2/open-houses" && request.Method == HttpMethod.Get ? Json(OpenHouseJson)
            : path == "/api/realestate/listings/2/open-houses" && request.Method == HttpMethod.Post ? Json(OpenHouseJson.Trim('[', ']'))
            : path == "/api/realestate/listings/2/open-houses/7" && request.Method == HttpMethod.Delete ? new HttpResponseMessage(HttpStatusCode.NoContent)
            : path == "/api/organization/local/units" && OrganizationInstalled ? Json(Units)
            : path == "/api/realestate/import/sources" ? Json(ImportJson)
            : path.StartsWith("/api/realestate/portal/agencies?", StringComparison.Ordinal) && request.Method == HttpMethod.Get ? Json(AgenciesJson)
            : path == "/api/realestate/portal/agencies/2/test" ? Json("{ \"ok\": false, \"message\": \"The source answered HTTP 401.\", \"sampleKey\": null }")
            : path.StartsWith("/api/realestate/portal/agreement/copies", StringComparison.Ordinal) ? Json("{ \"version\": \"2026-12-copy-1\", \"language\": \"en\", \"text\": \"I confirm that the portal may keep copies.\" }")
            : path.StartsWith("/api/realestate/portal/agencies/", StringComparison.Ordinal) && path.EndsWith("/copy-pictures", StringComparison.Ordinal) ? Json(AgenciesJson.Trim('[', ']').Split("},\n", 2)[0] + "}")
            : path.StartsWith("/api/realestate/portal/agreement", StringComparison.Ordinal) ? Json("{ \"version\": \"2026-12-1\", \"language\": \"en\", \"text\": \"I confirm that this agency allowed the portal.\" }")
            : path.StartsWith("/api/realestate/portal/agencies/", StringComparison.Ordinal) && path.EndsWith("/enabled", StringComparison.Ordinal) ? Json(AgenciesJson.Trim('[', ']').Split("},\n", 2)[0] + "}")
            : path == "/api/realestate/locations" ? Json(Places)
            : new HttpResponseMessage(HttpStatusCode.NotFound);
        return Task.FromResult(answer);
    }

    private static HttpResponseMessage Json(string json) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json")
    };
}

/// <summary>An open studio session as the Content Designer registers it: what a pane reads, and the layouts it was asked for.</summary>
public sealed class FakeStudioHandle(string postId) : IStudioHandle
{
    public string Studio => "contentdesigner";
    public string ContextKey => "content.post";
    public string ContextValue => postId;
    public string View { get; set; } = StudioViews.Desktop;
    public string Culture { get; set; } = "ar";
    public string? Selection { get; private set; }
    public long Revision { get; private set; } = 7;
    public List<StudioProblem> AllProblems { get; } = [];
    public List<(string View, IReadOnlyList<StudioLayoutOp> Ops, StudioLayoutOptions? Options)> Layouts { get; } = [];

    /// <summary>Set: the studio refuses every layout with this reason.</summary>
    public string? Refuse { get; set; }

    public event Action? Changed;

    public IReadOnlyList<StudioProblem> Problems(string? selection = null) =>
        [.. AllProblems.Where(p => selection is null || p.PartId == selection)];

    public Task<StudioLayoutResult> ApplyLayoutAsync(string view, IReadOnlyList<StudioLayoutOp> ops, StudioLayoutOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        Layouts.Add((view, ops, options));
        if (Refuse is not null) return Task.FromResult(StudioLayoutResult.Refused(StudioLayoutRefusals.Forbidden, Refuse, Revision));
        Revision++;
        Changed?.Invoke();
        return Task.FromResult(StudioLayoutResult.Done(Revision));
    }

    public bool Select(string? partId)
    {
        Selection = partId;
        Changed?.Invoke();
        return true;
    }

    public Task CheckAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
}
