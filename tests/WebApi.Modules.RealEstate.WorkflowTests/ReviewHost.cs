using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Contracts.Workflows;
using soft.square.net.WebApi.Data.Messaging;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data;
using soft.square.net.WebApi.Modules.RealEstate.UseCases;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Review;
using soft.square.net.WebApi.Modules.RealEstate.Web;
using soft.square.net.WebApi.Modules.RealEstate.Web.Review;

namespace soft.square.net.WebApi.Modules.RealEstate.WorkflowTests;

/// <summary>
/// The module's real workflow routes on a test server. What the platform's host provides is stood in for: sign-in (a header names the
/// caller), the tenant (<c>X-Tenant</c>), grants, the domain's identity, and the outbox, which here only adds a row to the module's
/// context, so a notice is saved with its change or not at all.
/// </summary>
public sealed class ReviewHost : IAsyncDisposable
{
    public const string Engine = "workflow-realestate";
    public const string Tenant = "acme";
    public const string Agent = "amira";
    public const string Reviewer = "rami";
    public static readonly Guid Agency = Guid.Parse("11111111-1111-1111-1111-111111111111");
    public static readonly Guid Branch = Guid.Parse("22222222-2222-2222-2222-222222222222");
    public static readonly Guid OtherAgency = Guid.Parse("33333333-3333-3333-3333-333333333333");

    private static readonly DateTimeOffset Now = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);
    private readonly string _database = Path.Combine(Path.GetTempPath(), $"realestate-{Guid.NewGuid():n}.db");
    private WebApplication _app = null!;

    public Grants Grants { get; } = new();

    public static string Scope(Guid unit) => $"unit:{UnitPathRules.Id(unit)}";

    public static async Task<ReviewHost> StartAsync()
    {
        var host = new ReviewHost();
        await host.StartCoreAsync();
        return host;
    }

    private async Task StartCoreAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        var services = builder.Services;
        services.AddHttpContextAccessor();
        services.AddAuthentication("test").AddScheme<AuthenticationSchemeOptions, HeaderSignIn>("test", null);
        services.AddAuthorization();
        services.AddSingleton(Grants);
        services.AddScoped<IAuthorizationHandler, PermissionHandler>();
        services.AddScoped<ITenantContext, HeaderTenant>();
        services.AddScoped<IAccessScopes, TestAccess>();
        services.AddSingleton<IWorkflowIdentities, RealEstateIdentity>();
        services.AddSingleton(TimeProvider.System);
        services.AddDbContext<RealEstateDbContext>(options => options.UseSqlite($"Data Source={_database};Default Timeout=30"));
        services.AddScoped<IIntegrationEvents, OutboxRows>();
        services.AddScoped<WorkflowCommandGuard>();
        services.AddScoped<WorkflowEventGuard>();
        services.AddScoped<WorkflowApproversGuard>();
        services.AddScoped<ListingWorkflowRecords>();
        services.AddScoped<ReviewWorkflowService>();
        services.AddScoped<IReviewAnnouncer, ReviewAnnouncer>();

        _app = builder.Build();
        _app.UseAuthentication();
        _app.UseAuthorization();
        var api = _app.MapGroup($"/api/{RealEstateModule.Id}");
        ReviewEndpoints.Map(api.MapGroup("/workflow/listings"), api);
        await _app.StartAsync();

        await InDatabaseAsync(async db =>
        {
            await db.Database.EnsureCreatedAsync();
            return await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;");
        });

        Reset();
    }

    /// <summary>The rights of the happy path, in the tenant: whatever an earlier check took away comes back.</summary>
    public void Reset()
    {
        Grants.Add(Tenant, Engine, RealEstatePermissions.WorkflowCommand, AccessScope.Tenant);
        Grants.Add(Tenant, Agent, RealEstatePermissions.Write, Scope(Branch));
        Grants.Add(Tenant, Reviewer, RealEstatePermissions.Review, Scope(Agency));
    }

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        File.Delete(_database);
    }

    public async Task<T> InDatabaseAsync<T>(Func<RealEstateDbContext, Task<T>> work, string tenant = Tenant)
    {
        await using var scope = _app.Services.CreateAsyncScope();
        var db = new RealEstateDbContext(scope.ServiceProvider.GetRequiredService<DbContextOptions<RealEstateDbContext>>(), new FixedTenant(tenant));
        return await work(db);
    }

    /// <summary>A complete draft of the agent in the branch (a unit of the agency), saved.</summary>
    public async Task<Listing> DraftAsync(Guid? agency = null, string agent = Agent)
    {
        var root = agency ?? Agency;
        var details = new ListingDetails("شقة في التجمع", ListingPurpose.ForSale, "Residential", "Apartment", 2_500_000m, "EGP",
            BedroomsTotal: 3, LivingArea: 150m, Country: "EG", City: "القاهرة");
        return await InDatabaseAsync(async db =>
        {
            var listing = Listing.Create(agent, details, Now);
            listing.SetUnit(Branch, $"/{UnitPathRules.Id(root)}/{UnitPathRules.Id(Branch)}", Now);
            db.Listings.Add(listing);
            await db.SaveChangesAsync();
            return listing;
        });
    }

    /// <summary>A draft the agent submitted: the occurrence and the notice are saved with the change, as the handler does.</summary>
    public async Task<Listing> SubmittedAsync(Guid? agency = null) => await ChangeAsync(await DraftAsync(agency), l => l.SubmitForReview(Now), ReviewWorkflow.Submitted);

    public Task<Listing> ChangeAsync(Listing saved, Action<Listing> change, string happening) =>
        InDatabaseAsync(async db =>
        {
            var listing = await db.Listings.SingleAsync(l => l.Id == saved.Id);
            change(listing);
            new ReviewAnnouncer(db, new OutboxRows(db, new FixedTenant(Tenant)), TimeProvider.System).Announce(listing, happening);
            await db.SaveChangesAsync();
            return listing;
        });

    /// <summary>A listing whose submission the engine confirmed with a run.</summary>
    public async Task<(Listing Listing, string RunId)> StartedAsync(Guid? agency = null)
    {
        var listing = await SubmittedAsync(agency);
        var runId = NewRunId();
        (await ConfirmAsync(await NoticeAsync(listing.Id, ReviewWorkflow.Submitted), runId)).EnsureSuccessStatusCode();
        return (await ReadAsync(listing.Id), runId);
    }

    public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string? caller, object? body = null, string tenant = Tenant, string? actor = null)
    {
        using var client = _app.GetTestClient();
        var request = new HttpRequestMessage(method, $"/api/{RealEstateModule.Id}/{path}");
        if (caller is not null) request.Headers.Add("X-Test-User", caller);
        if (actor is not null) request.Headers.Add("X-Test-Actor", actor);
        request.Headers.Add("X-Tenant", tenant);
        if (body is not null) request.Content = JsonContent.Create(body);
        return await client.SendAsync(request);
    }

    /// <summary>The notice the module put in its outbox for a listing's happening (the latest one).</summary>
    public async Task<WorkflowSignal> NoticeAsync(int listingId, string happening, string tenant = Tenant)
    {
        var rows = await InDatabaseAsync(db => db.Set<OutboxMessage>().AsNoTracking().ToListAsync(), tenant);
        return rows.Select(r => IntegrationEnvelope.Parse(r.Envelope))
            .Where(e => e.TenantId == tenant && e.Type == WorkflowSignal.TypeOf(RealEstateModule.Id))
            .Select(e => e.DataAs<WorkflowSignal>())
            .Last(n => n.Event == happening && n.Record.EndsWith(":" + listingId, StringComparison.Ordinal));
    }

    public Task<HttpResponseMessage> ConfirmAsync(WorkflowSignal notice, string runId, string caller = Engine, string tenant = Tenant, string? area = null) =>
        SendAsync(HttpMethod.Post, $"workflow/listings/{notice.Record.Split(':')[2]}/{notice.Event}", caller,
            new WorkflowEventConfirmRequest(notice.Occurrence, runId, notice.Record, area ?? notice.Area), tenant);

    public static string NewRunId() => "wr" + Guid.NewGuid().ToString("n");

    public static string Record(Listing listing) => $"realestate:listing:{listing.Id}";

    public static string AreaOf(Listing listing) => ReviewWorkflow.Area(listing);

    public static WorkflowCommandEnvelope Decision(Listing listing, string runId, string person = Reviewer, string? text = null, string action = ReviewWorkflow.Publish) =>
        new(Guid.NewGuid().ToString("n"), runId, Record(listing), AreaOf(listing), listing.Version,
            new(person, "task1"), text is null ? null
                : action is ReviewWorkflow.Return or ReviewWorkflow.Reject
                    ? JsonSerializer.SerializeToElement(new { reason = text })
                    : JsonSerializer.SerializeToElement(new { note = text }));

    public Task<HttpResponseMessage> CommandAsync(WorkflowCommandEnvelope command, string action, string caller = Engine, string tenant = Tenant) =>
        SendAsync(HttpMethod.Post, $"workflow/listings/{command.Record.Split(':')[2]}/{action}", caller, command, tenant);

    public Task<HttpResponseMessage> ApproversAsync(WorkflowApproversRequest asked, string caller = Engine, string tenant = Tenant) =>
        SendAsync(HttpMethod.Post, $"workflow/listings/{asked.Record.Split(':')[2]}/approvers", caller, asked, tenant);

    public Task<Listing> ReadAsync(int id) => InDatabaseAsync(db => db.Listings.AsNoTracking().SingleAsync(l => l.Id == id));

    private sealed class HeaderSignIn(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync() =>
            Task.FromResult(Request.Headers["X-Test-User"].ToString() is { Length: > 0 } user
                ? AuthenticateResult.Success(new(new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", user)], "test")), "test"))
                : AuthenticateResult.NoResult());
    }

    private sealed class HeaderTenant(IHttpContextAccessor http) : ITenantContext
    {
        public TenantInfo? Tenant => http.HttpContext?.Request.Headers["X-Tenant"].ToString() is { Length: > 0 } id ? new FixedTenant(id).Tenant : null;
        public string? ResolvedBy => "header";
    }

    private sealed class FixedTenant(string id) : ITenantContext
    {
        public TenantInfo? Tenant { get; } = new(id, id, TenantStatus.Active, [], "test", id);
        public string? ResolvedBy => "test";
    }

    private sealed class RealEstateIdentity : IWorkflowIdentities
    {
        public string? ClientIdOf(string domain) => domain == ReviewWorkflow.Domain ? Engine : null;
    }

    private sealed class TestAccess(IHttpContextAccessor http, ITenantContext tenant, Grants grants) : IAccessScopes
    {
        public string? UserId => http.HttpContext?.User.FindFirst("sub")?.Value;

        public string? ActorId => http.HttpContext?.Request.Headers["X-Test-Actor"].ToString() is { Length: > 0 } actor ? actor : null;

        private string Here => tenant.Tenant!.Id;

        public Task<bool> HasPermissionAsync(string permission, CancellationToken ct = default) =>
            Task.FromResult(grants.Scopes(Here, UserId, permission).Any());

        public Task<bool> HasPermissionAsync(string permission, IReadOnlyCollection<string> resourceScopes, CancellationToken ct = default) =>
            UserHasPermissionAsync(UserId!, permission, resourceScopes, ct);

        public Task<IReadOnlyList<string>> ScopesAsync(string permission, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<string>>([.. grants.Scopes(Here, UserId, permission)]);

        public Task<IReadOnlyCollection<string>> PermissionsAsync(CancellationToken ct = default) => throw new NotSupportedException();

        public Task<bool> UserHasPermissionAsync(string userId, string permission, IReadOnlyCollection<string> resourceScopes, CancellationToken ct = default) =>
            Task.FromResult(grants.Scopes(Here, userId, permission).Any(scope => scope == AccessScope.Tenant || resourceScopes.Contains(scope)));
    }

    private sealed class PermissionHandler(IAccessScopes access) : AuthorizationHandler<PermissionRequirement>
    {
        protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
        {
            foreach (var permission in requirement.AnyOf)
                if (await access.HasPermissionAsync(permission))
                {
                    context.Succeed(requirement);
                    return;
                }
        }
    }

    private sealed class OutboxRows(RealEstateDbContext db, ITenantContext tenant) : IIntegrationEvents
    {
        public IntegrationEnvelope Publish(string type, object data, string subject, string? unitPath = null, string? orgId = null)
        {
            var envelope = new IntegrationEnvelope(Guid.NewGuid(), type, tenant.Tenant!.Id, subject, DateTimeOffset.UtcNow,
                Guid.NewGuid().ToString("n"), RealEstateModule.Id, JsonSerializer.SerializeToElement(data, IntegrationEnvelope.JsonOptions), orgId, unitPath);
            db.Set<OutboxMessage>().Add(new OutboxMessage
            {
                Id = envelope.Id, Type = type, TenantId = envelope.TenantId, OccurredAt = envelope.OccurredAt,
                Envelope = JsonSerializer.Serialize(envelope, IntegrationEnvelope.JsonOptions)
            });
            return envelope;
        }
    }
}

public sealed class Grants
{
    private readonly ConcurrentDictionary<(string Tenant, string User, string Permission, string Scope), bool> _all = new();

    public void Add(string tenant, string user, string permission, string scope) => _all[(tenant, user, permission, scope)] = true;

    public void Remove(string tenant, string user, string permission)
    {
        foreach (var key in _all.Keys.Where(k => k.Tenant == tenant && k.User == user && k.Permission == permission))
            _all.TryRemove(key, out _);
    }

    public IEnumerable<string> Scopes(string tenant, string? user, string permission) =>
        _all.Keys.Where(k => k.Tenant == tenant && k.User == user && k.Permission == permission).Select(k => k.Scope);
}
