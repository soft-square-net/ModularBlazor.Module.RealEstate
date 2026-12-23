using System.Text.Json.Nodes;
using Ardalis.Specification;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.RealEstate.Core.ImportAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.PortalAgencyAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.PortalAgencyAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Import;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Portal;

namespace soft.square.net.WebApi.Modules.RealEstate.UnitTests.Portal;

/// <summary>The job's second loop: it reads the enabled agencies of each tenant's registry, finishes pending take-downs, and never reads an agency it must not.</summary>
public sealed class ImportJobRegistryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly FakeSecretProtector _protector = new();

    private sealed class EmptySource : IResoSource
    {
        public async IAsyncEnumerable<JsonObject> PullAsync(DateTimeOffset? since, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct) { await Task.CompletedTask; yield break; }
        public async IAsyncEnumerable<string> PullKeysAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct) { await Task.CompletedTask; yield break; }
        public Task<JsonObject?> GetAsync(string key, CancellationToken ct) => Task.FromResult<JsonObject?>(null);
        public void Dispose() { }
    }

    private PortalAgency Agency(string slug = "cairo-homes", bool enabled = true, string baseUrl = "https://feed.agency.example/reso")
    {
        var agency = PortalAgency.Create(PortalAgencyRulesTests.Details(slug) with { BaseUrl = baseUrl }, Now);
        agency.SetProtectedSecret(_protector.Protect(PortalAgencySource.ScopeOf("acme", slug), "s3cret"), Now);
        agency.AcceptAgreement("v", "staff-1", Now);
        agency.Enable(Now);
        if (!enabled) agency.Disable(Now);
        return agency;
    }

    private (ImportJob Job, IResoSourceFactory Factory, IRepository<PortalAgency> Agencies) Build(IReadOnlyList<PortalAgency> enabled, IReadOnlyList<PortalAgency> pending, params TenantInfo[] tenants)
    {
        var directory = Substitute.For<ITenantDirectory>();
        directory.All.Returns(tenants);
        var agencies = Substitute.For<IRepository<PortalAgency>>();
        agencies.ListAsync(Arg.Is<ISpecification<PortalAgency>>(s => s is EnabledPortalAgenciesSpec), Arg.Any<CancellationToken>()).Returns(enabled.ToList());
        agencies.ListAsync(Arg.Is<ISpecification<PortalAgency>>(s => s is TakeDownPendingPortalAgenciesSpec), Arg.Any<CancellationToken>()).Returns(pending.ToList());
        agencies.ListAsync(Arg.Is<ISpecification<PortalAgency>>(s => s is CopyCleanupPendingPortalAgenciesSpec), Arg.Any<CancellationToken>()).Returns(new List<PortalAgency>());
        var rows = Substitute.For<IRepository<ImportedListing>>();
        rows.ListAsync(Arg.Any<ISpecification<ImportedListing>>(), Arg.Any<CancellationToken>()).Returns(new List<ImportedListing>());
        var clock = new TestClock(Now);
        var runner = new ImportRunner(Substitute.For<IRepository<Listing>>(), rows, Substitute.For<IRepository<ImportState>>(), Substitute.For<IIntegrationEvents>(), clock, NullLogger<ImportRunner>.Instance);
        var services = new ServiceCollection()
            .AddSingleton(Substitute.For<ITenantScopeInitializer>()).AddSingleton(runner).AddSingleton(agencies).AddSingleton<TimeProvider>(clock)
            .AddSingleton(new PictureCopier(Substitute.For<IRepository<Listing>>(), Substitute.For<IRepository<ImportState>>(), Substitute.For<IPictureFetcher>(),
                Substitute.For<IIntegrationEvents>(), Substitute.For<IOptionsMonitor<ImportOptions>>(), clock, NullLogger<PictureCopier>.Instance))
            .AddSingleton<ISecretProtector>(_protector).BuildServiceProvider();
        var factory = Substitute.For<IResoSourceFactory>();
        factory.Create(Arg.Any<string>(), Arg.Any<ImportSourceOptions>()).Returns(_ => new EmptySource());
        var monitor = Substitute.For<IOptionsMonitor<ImportOptions>>();
        monitor.CurrentValue.Returns(new ImportOptions { AllowedHosts = ["feed.agency.example", "id.agency.example"] });
        return (new ImportJob(directory, services, factory, monitor, NullLogger<ImportJob>.Instance), factory, agencies);
    }

    private static TenantInfo Tenant(string id, TenantStatus status = TenantStatus.Active) => new(id, id, status, [], "", "");

    [Fact]
    public async Task AnEnabledAllowedAgencyIsReadAsItsOwnSourceWithItsSecretInItsTenant()
    {
        var (job, factory, _) = Build([Agency()], [], Tenant("acme"));

        (await job.RunRegistryOnceAsync(Ct)).ShouldBe(1);

        factory.Received(1).Create("agency:cairo-homes", Arg.Is<ImportSourceOptions>(o =>
            o.ClientSecret == "s3cret" && o.Tenant == "acme" && o.Interval == TimeSpan.FromMinutes(60) && !o.AllowPrivateAddresses));
    }

    [Fact]
    public async Task AnAgencyWhoseAddressIsNoLongerAllowedIsNotRead()
    {
        var (job, factory, _) = Build([Agency(baseUrl: "https://elsewhere.example/reso")], [], Tenant("acme"));

        (await job.RunRegistryOnceAsync(Ct)).ShouldBe(0);

        factory.DidNotReceiveWithAnyArgs().Create(default!, default!);
    }

    [Fact]
    public async Task ASuspendedTenantIsLeftAlone()
    {
        var (job, factory, agencies) = Build([Agency()], [], Tenant("frozen", TenantStatus.Suspended));

        (await job.RunRegistryOnceAsync(Ct)).ShouldBe(0);

        factory.DidNotReceiveWithAnyArgs().Create(default!, default!);
        await agencies.DidNotReceiveWithAnyArgs().ListAsync(default(ISpecification<PortalAgency>)!, default);
    }

    [Fact]
    public async Task APendingTakeDownIsFinishedAndTheAgencyIsNotRead()
    {
        var off = Agency("old-agency", enabled: false);
        off.TakeDownPending.ShouldBeTrue();
        var (job, factory, agencies) = Build([], [off], Tenant("acme"));

        (await job.RunRegistryOnceAsync(Ct)).ShouldBe(0);

        off.TakeDownPending.ShouldBeFalse();                                // nothing was left to take down
        await agencies.Received(1).UpdateAsync(off, Arg.Any<CancellationToken>());
        factory.DidNotReceiveWithAnyArgs().Create(default!, default!);
    }

    [Fact]
    public async Task OneAgencyThatBlowsUpDoesNotStopTheNext()
    {
        var (job, factory, _) = Build([Agency("a-broken"), Agency("b-fine")], [], Tenant("acme"));
        factory.Create("agency:a-broken", Arg.Any<ImportSourceOptions>()).Returns(_ => throw new InvalidOperationException("boom"));

        (await job.RunRegistryOnceAsync(Ct)).ShouldBe(1);
    }
}
