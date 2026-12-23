using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Modules.RealEstate.Core.ImportAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.Core.PortalAgencyAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Import;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Portal;

namespace soft.square.net.WebApi.Modules.RealEstate.IntegrationTests.Data;

/// <summary>The portal registry against a real database (SQLite): the whole life of an agency, with the job that reads it.</summary>
public sealed class PortalOnDatabase : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly RealEstateDatabase _database = new();
    private readonly TestClock _clock = new(Now);
    private readonly Protector _protector = new();
    private readonly IIntegrationEvents _events = Substitute.For<IIntegrationEvents>();
    private readonly ImportOptions _import = new() { AllowedHosts = ["feed.agency.example", "*.agency.example"] };

    public void Dispose() => _database.Dispose();

    private sealed class Protector : ISecretProtector
    {
        public string Protect(SecretScope scope, string secret) => $"enc[{scope.TenantId}|{scope.Subject}]:" + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(secret));

        public string Unprotect(SecretScope scope, string protectedValue) =>
            TryUnprotect(scope, protectedValue, out var secret) ? secret! : throw new System.Security.Cryptography.CryptographicException();

        public bool TryUnprotect(SecretScope scope, string protectedValue, out string? secret)
        {
            var prefix = $"enc[{scope.TenantId}|{scope.Subject}]:";
            secret = protectedValue.StartsWith(prefix, StringComparison.Ordinal) ? System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(protectedValue[prefix.Length..])) : null;
            return secret is not null;
        }
    }

    private sealed class FeedFactory(IReadOnlyList<JsonObject> records) : IResoSourceFactory
    {
        public IResoSource Create(string name, ImportSourceOptions options) => new Feed(records);
    }

    private sealed class Feed(IReadOnlyList<JsonObject> records) : IResoSource
    {
        public async IAsyncEnumerable<JsonObject> PullAsync(DateTimeOffset? since, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            foreach (var r in records) { await Task.Yield(); yield return r; }
        }

        public async IAsyncEnumerable<string> PullKeysAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            foreach (var r in records) { await Task.Yield(); yield return (string)r["ListingKey"]!; }
        }

        public Task<JsonObject?> GetAsync(string key, CancellationToken ct) => Task.FromResult(records.FirstOrDefault(r => (string)r["ListingKey"]! == key));
        public void Dispose() { }
    }

    private static JsonObject Record(string key, string modified = "2026-12-20T08:00:00Z") => new()
    {
        ["ListingKey"] = key, ["StandardStatus"] = "Active", ["ListPrice"] = 1_000_000m, ["PropertyType"] = "Residential", ["PropertySubType"] = "Apartment",
        ["City"] = "Cairo", ["Country"] = "EG", ["BedroomsTotal"] = 2, ["ModificationTimestamp"] = modified
    };

    private static PortalAgencyInput Input(string slug = "cairo-homes", string baseUrl = "https://feed.agency.example/reso", string secret = "s3cret-value", int interval = 60) =>
        new(slug, "بيوت القاهرة", "Cairo Homes", null, null, baseUrl, null, "https://id.agency.example/token", "portal", secret, null, "svc-portal", "EGP", interval);

    private IOptionsMonitor<ImportOptions> Monitor()
    {
        var monitor = Substitute.For<IOptionsMonitor<ImportOptions>>();
        monitor.CurrentValue.Returns(_import);
        return monitor;
    }

    private static ITenantContext TenantOf(string id)
    {
        var tenant = Substitute.For<ITenantContext>();
        tenant.Tenant.Returns(new TenantInfo(id, id, TenantStatus.Active, [], "", ""));
        return tenant;
    }

    private static IAccessScopes Staff()
    {
        var access = Substitute.For<IAccessScopes>();
        access.UserId.Returns("staff-1");
        return access;
    }

    private async Task<Ardalis.Result.Result<PortalAgencyDto>> CreateAsync(PortalAgencyInput input, string tenant = "acme")
    {
        await using var c = _database.For(tenant);
        return await new CreatePortalAgencyHandler(new EfRepository<PortalAgency>(c), new EfRepository<ImportState>(c), new EfRepository<ImportedListing>(c), _protector, TenantOf(tenant), Monitor(), _clock)
            .Handle(new CreatePortalAgencyCommand(input), Ct);
    }

    private async Task<Ardalis.Result.Result<PortalAgencyDto>> UpdateAsync(int id, int version, PortalAgencyInput input)
    {
        await using var c = _database.For("acme");
        return await new UpdatePortalAgencyHandler(new EfRepository<PortalAgency>(c), new EfRepository<ImportState>(c), new EfRepository<ImportedListing>(c), _protector, TenantOf("acme"), Monitor(), _clock)
            .Handle(new UpdatePortalAgencyCommand(id, version, input), Ct);
    }

    private async Task<Ardalis.Result.Result<PortalAgencyDto>> SwitchAsync(int id, int version, bool enabled, bool accept = false)
    {
        await using var c = _database.For("acme");
        var runner = new ImportRunner(new EfRepository<Listing>(c), new EfRepository<ImportedListing>(c), new EfRepository<ImportState>(c), _events, _clock, NullLogger<ImportRunner>.Instance);
        return await new SetPortalAgencyEnabledHandler(new EfRepository<PortalAgency>(c), new EfRepository<ImportState>(c), new EfRepository<ImportedListing>(c), runner, Staff(), TenantOf("acme"), Monitor(), _clock)
            .Handle(new SetPortalAgencyEnabledCommand(id, version, enabled, accept), Ct);
    }

    private async Task<IReadOnlyList<PortalAgencyDto>> ListAsync(bool deleted = false, string tenant = "acme")
    {
        await using var c = _database.For(tenant);
        var result = await new ListPortalAgenciesHandler(new EfRepository<PortalAgency>(c), new EfRepository<ImportState>(c), new EfRepository<ImportedListing>(c), TenantOf(tenant), Monitor(), _clock)
            .Handle(new ListPortalAgenciesQuery(deleted), Ct);
        return result.Value;
    }

    private async Task<int> RunJobAsync(params JsonObject[] records)
    {
        var services = new ServiceCollection()
            .AddSingleton(Substitute.For<ITenantScopeInitializer>()).AddSingleton<TimeProvider>(_clock).AddSingleton<ISecretProtector>(_protector)
            .AddScoped(_ => _database.For("acme"))
            .AddScoped<IRepository<PortalAgency>>(sp => new EfRepository<PortalAgency>(sp.GetRequiredService<RealEstateDbContext>()))
            .AddScoped(sp =>
            {
                var c = sp.GetRequiredService<RealEstateDbContext>();
                var pictures = Substitute.For<IOptionsMonitor<ImportOptions>>();
                pictures.CurrentValue.Returns(new ImportOptions());
                return new PictureCopier(new EfRepository<Listing>(c), new EfRepository<ImportState>(c), Substitute.For<IPictureFetcher>(), _events, pictures, _clock, NullLogger<PictureCopier>.Instance);
            })
            .AddScoped(sp =>
            {
                var c = sp.GetRequiredService<RealEstateDbContext>();
                return new ImportRunner(new EfRepository<Listing>(c), new EfRepository<ImportedListing>(c), new EfRepository<ImportState>(c), _events, _clock, NullLogger<ImportRunner>.Instance);
            })
            .BuildServiceProvider();
        var directory = Substitute.For<ITenantDirectory>();
        directory.All.Returns([new TenantInfo("acme", "acme", TenantStatus.Active, [], "", "")]);
        var job = new ImportJob(directory, services, new FeedFactory(records), Monitor(), NullLogger<ImportJob>.Instance);
        return await job.RunRegistryOnceAsync(Ct);
    }

    private async Task<List<Listing>> ListingsAsync()
    {
        await using var c = _database.For("acme");
        var repo = new EfRepository<Listing>(c);
        var all = new List<Listing>();
        foreach (var l in await repo.ListAsync(Ct)) all.Add((await repo.FirstOrDefaultAsync(new ListingByIdSpec(l.Id), Ct))!);
        return all;
    }

    [Fact]
    public async Task TheSecretIsStoredProtectedAndNeverComesBack()
    {
        var created = (await CreateAsync(Input())).Value;

        created.HasSecret.ShouldBeTrue();
        JsonSerializer.Serialize(created).ShouldNotContain("s3cret-value");
        JsonSerializer.Serialize(await ListAsync()).ShouldNotContain("s3cret-value");
        await using var c = _database.For("acme");
        var row = (await new EfRepository<PortalAgency>(c).ListAsync(Ct)).Single();
        row.ProtectedSecret.ShouldNotBeNullOrEmpty();
        row.ProtectedSecret.ShouldNotContain("s3cret-value");
        _protector.Unprotect(PortalAgencySource.ScopeOf("acme", "cairo-homes"), row.ProtectedSecret!).ShouldBe("s3cret-value");
    }

    [Fact]
    public async Task AnAddressOffTheHostsAllowListIsRefusedAtCreation()
    {
        var result = await CreateAsync(Input(baseUrl: "https://elsewhere.example/reso"));

        result.IsSuccess.ShouldBeFalse();
        result.Status.ShouldBe(Ardalis.Result.ResultStatus.Invalid);
        (await ListAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task TheSameShortNameIsTakenOncePerTenantAndStaysTakenWhenDeleted()
    {
        var first = (await CreateAsync(Input())).Value;

        (await CreateAsync(Input())).Status.ShouldBe(Ardalis.Result.ResultStatus.Conflict);
        (await CreateAsync(Input(), tenant: "beta")).IsSuccess.ShouldBeTrue();                       // another tenant's registry is its own
        (await ListAsync(tenant: "beta")).Count.ShouldBe(1);
        (await ListAsync()).Single().Id.ShouldBe(first.Id);

        await using (var c = _database.For("acme"))
            await new DeletePortalAgencyHandler(new EfRepository<PortalAgency>(c), _clock).Handle(new DeletePortalAgencyCommand(first.Id, first.Version), Ct);
        (await CreateAsync(Input())).Status.ShouldBe(Ardalis.Result.ResultStatus.Conflict);          // the slug stays reserved
        (await ListAsync()).ShouldBeEmpty();
        (await ListAsync(deleted: true)).Single().Deleted.ShouldBeTrue();
    }

    [Fact]
    public async Task ItCannotBeSwitchedOnWithoutTheAgreementAndRecordsWhoAcceptedIt()
    {
        var agency = (await CreateAsync(Input())).Value;

        var refused = await SwitchAsync(agency.Id, agency.Version, enabled: true);
        refused.Status.ShouldBe(Ardalis.Result.ResultStatus.Invalid);

        var on = (await SwitchAsync(agency.Id, agency.Version, enabled: true, accept: true)).Value;
        (on.Enabled, on.AgreementBy, on.AgreementVersion, on.AgreementCurrent).ShouldBe((true, "staff-1", PortalAgreement.Version, true));
    }

    [Fact]
    public async Task TheConnectionIsLockedWhileOnButNamesAndSecretCanChange()
    {
        var agency = (await CreateAsync(Input())).Value;
        var on = (await SwitchAsync(agency.Id, agency.Version, enabled: true, accept: true)).Value;

        (await UpdateAsync(on.Id, on.Version, Input(baseUrl: "https://other.agency.example/reso"))).Status.ShouldBe(Ardalis.Result.ResultStatus.Conflict);

        var renamed = await UpdateAsync(on.Id, on.Version, Input(secret: "") with { NameEn = "Cairo Homes Ltd", IntervalMinutes = 30 });
        renamed.IsSuccess.ShouldBeTrue();
        (renamed.Value.NameEn, renamed.Value.IntervalMinutes, renamed.Value.HasSecret).ShouldBe(("Cairo Homes Ltd", 30, true));    // an empty secret keeps the saved one

        var rotated = await UpdateAsync(on.Id, renamed.Value.Version, Input(secret: "new-secret") with { IntervalMinutes = 30 });
        rotated.IsSuccess.ShouldBeTrue();
        await using var c = _database.For("acme");
        _protector.Unprotect(PortalAgencySource.ScopeOf("acme", "cairo-homes"), (await new EfRepository<PortalAgency>(c).ListAsync(Ct)).Single().ProtectedSecret!).ShouldBe("new-secret");
    }

    [Fact]
    public async Task ALostRaceOnTheVersionIsAConflict()
    {
        var agency = (await CreateAsync(Input())).Value;
        await UpdateAsync(agency.Id, agency.Version, Input(secret: "") with { NameEn = "First" });

        (await UpdateAsync(agency.Id, agency.Version, Input(secret: "") with { NameEn = "Second" })).Status.ShouldBe(Ardalis.Result.ResultStatus.Conflict);
    }

    [Fact]
    public async Task AnAgencyIsReadTakenDownWhenSwitchedOffAndComesBackWhenSwitchedOn()
    {
        var agency = (await CreateAsync(Input())).Value;
        JsonObject[] feed = [Record("a"), Record("b")];

        (await RunJobAsync(feed)).ShouldBe(0);                                                         // switched off: nothing is read

        var on = (await SwitchAsync(agency.Id, agency.Version, enabled: true, accept: true)).Value;
        (await RunJobAsync(feed)).ShouldBe(1);
        var listings = await ListingsAsync();
        listings.Count.ShouldBe(2);
        listings.ShouldAllBe(l => l.Status == ListingStatus.Active && l.Origin == ListingOrigin.Imported);
        (await ListAsync()).Single().Listings.ShouldBe(2);

        var off = (await SwitchAsync(on.Id, on.Version, enabled: false)).Value;
        (off.Enabled, off.TakeDownPending).ShouldBe((false, false));                                   // few listings: all taken down at once
        (await ListingsAsync()).ShouldAllBe(l => l.Status == ListingStatus.Expired);                    // never deleted
        (await ListAsync()).Single().TakenDown.ShouldBe(2);
        (await RunJobAsync(feed)).ShouldBe(0);                                                         // and it is not read while off

        var again = (await SwitchAsync(off.Id, off.Version, enabled: true)).Value;                     // the agreement is current: no new tick needed
        again.Enabled.ShouldBeTrue();
        (await RunJobAsync(feed)).ShouldBe(1);                                                         // read from the start: the listings return
        (await ListingsAsync()).ShouldAllBe(l => l.Status == ListingStatus.Active);
        (await ListAsync()).Single().TakenDown.ShouldBe(0);
    }

    [Fact]
    public async Task ABigTakeDownIsFinishedByTheJobInBatches()
    {
        var agency = (await CreateAsync(Input())).Value;
        var on = (await SwitchAsync(agency.Id, agency.Version, enabled: true, accept: true)).Value;
        var feed = Enumerable.Range(0, SetPortalAgencyEnabledHandler.FirstBatch + 5).Select(i => Record("k" + i)).ToArray();
        await RunJobAsync(feed);

        var off = (await SwitchAsync(on.Id, on.Version, enabled: false)).Value;

        off.TakeDownPending.ShouldBeTrue();                                                            // more than the first batch: the job comes back for the rest
        off.TakenDown.ShouldBe(SetPortalAgencyEnabledHandler.FirstBatch);
        (await RunJobAsync()).ShouldBe(0);
        var after = (await ListAsync()).Single();
        (after.TakeDownPending, after.TakenDown).ShouldBe((false, SetPortalAgencyEnabledHandler.FirstBatch + 5));
    }

    [Fact]
    public async Task AnAgencyThatIsOnCannotBeDeletedAndADeletedOneComesBackSwitchedOff()
    {
        var agency = (await CreateAsync(Input())).Value;
        var on = (await SwitchAsync(agency.Id, agency.Version, enabled: true, accept: true)).Value;

        await using (var c = _database.For("acme"))
            (await new DeletePortalAgencyHandler(new EfRepository<PortalAgency>(c), _clock).Handle(new DeletePortalAgencyCommand(on.Id, on.Version), Ct)).Status.ShouldBe(Ardalis.Result.ResultStatus.Conflict);

        var off = (await SwitchAsync(on.Id, on.Version, enabled: false)).Value;
        await using (var c = _database.For("acme"))
            (await new DeletePortalAgencyHandler(new EfRepository<PortalAgency>(c), _clock).Handle(new DeletePortalAgencyCommand(off.Id, off.Version), Ct)).IsSuccess.ShouldBeTrue();

        var deleted = (await ListAsync(deleted: true)).Single();
        await using var c2 = _database.For("acme");
        var restored = (await new RestorePortalAgencyHandler(new EfRepository<PortalAgency>(c2), new EfRepository<ImportState>(c2), new EfRepository<ImportedListing>(c2), TenantOf("acme"), Monitor(), _clock)
            .Handle(new RestorePortalAgencyCommand(deleted.Id, deleted.Version), Ct)).Value;
        (restored.Deleted, restored.Enabled).ShouldBe((false, false));
    }
}
