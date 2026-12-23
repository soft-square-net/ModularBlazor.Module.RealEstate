using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.RealEstate.Core.ImportAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Import;

namespace soft.square.net.WebApi.Modules.RealEstate.UnitTests.Import;

/// <summary>The job: which sources it reads, in which tenant, and that one failing source does not stop the others.</summary>
public sealed class ImportJobTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class EmptySource : IResoSource
    {
        public async IAsyncEnumerable<JsonObject> PullAsync(DateTimeOffset? since, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            await Task.CompletedTask;
            yield break;
        }

        public async IAsyncEnumerable<string> PullKeysAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            await Task.CompletedTask;
            yield break;
        }

        public Task<JsonObject?> GetAsync(string key, CancellationToken ct) => Task.FromResult<JsonObject?>(null);
        public void Dispose() { }
    }

    private static ImportSourceOptions Good(string tenant, bool enabled = true) =>
        new() { Enabled = enabled, BaseUrl = "https://mls.example/reso", Tenant = tenant, ListAgentUserId = "svc" };

    private static TenantInfo Tenant(string id, TenantStatus status = TenantStatus.Active) => new(id, id, status, [], "", "");

    private (ImportJob Job, IResoSourceFactory Factory, ITenantScopeInitializer Initializer) Build(ImportOptions options, params TenantInfo[] tenants)
    {
        var directory = Substitute.For<ITenantDirectory>();
        directory.All.Returns(tenants);
        var initializer = Substitute.For<ITenantScopeInitializer>();
        var states = Substitute.For<IRepository<ImportState>>();
        var rows = Substitute.For<IRepository<ImportedListing>>();
        rows.ListAsync(Arg.Any<Ardalis.Specification.ISpecification<ImportedListing>>(), Arg.Any<CancellationToken>()).Returns(new List<ImportedListing>());
        var runner = new ImportRunner(Substitute.For<IRepository<Listing>>(), rows, states, Substitute.For<IIntegrationEvents>(), new TestClock(), NullLogger<ImportRunner>.Instance);
        var services = new ServiceCollection().AddSingleton(initializer).AddSingleton(runner).BuildServiceProvider();
        var factory = Substitute.For<IResoSourceFactory>();
        factory.Create(Arg.Any<string>(), Arg.Any<ImportSourceOptions>()).Returns(_ => new EmptySource());
        var monitor = Substitute.For<IOptionsMonitor<ImportOptions>>();
        monitor.CurrentValue.Returns(options);
        return (new ImportJob(directory, services, factory, monitor, NullLogger<ImportJob>.Instance), factory, initializer);
    }

    [Fact]
    public async Task ItReadsEnabledSourcesInTheirOwnTenantAndSkipsTheRest()
    {
        var bad = Good("acme");
        bad.BaseUrl = "http://mls.example/reso";
        var options = new ImportOptions
        {
            Sources =
            {
                ["ok"] = Good("acme"), ["off"] = Good("acme", enabled: false), ["bad-settings"] = bad,
                ["unknown-tenant"] = Good("nobody"), ["suspended-tenant"] = Good("frozen"), ["other"] = Good("globex")
            }
        };
        var (job, factory, initializer) = Build(options, Tenant("acme"), Tenant("frozen", TenantStatus.Suspended), Tenant("globex"));

        (await job.RunOnceAsync(Ct)).ShouldBe(2);                          // "ok" and "other"

        factory.Received(1).Create("ok", Arg.Any<ImportSourceOptions>());
        factory.Received(1).Create("other", Arg.Any<ImportSourceOptions>());
        factory.ReceivedWithAnyArgs(2).Create(default!, default!);
        initializer.Received(1).Use(Arg.Is<TenantInfo>(t => t.Id == "acme"), Arg.Any<string>());
        initializer.Received(1).Use(Arg.Is<TenantInfo>(t => t.Id == "globex"), Arg.Any<string>());
    }

    [Fact]
    public async Task OneSourceThatBlowsUpDoesNotStopTheOthers()
    {
        var options = new ImportOptions { Sources = { ["a-broken"] = Good("acme"), ["b-fine"] = Good("acme") } };
        var (job, factory, _) = Build(options, Tenant("acme"));
        factory.Create("a-broken", Arg.Any<ImportSourceOptions>()).Returns(_ => throw new InvalidOperationException("boom"));

        (await job.RunOnceAsync(Ct)).ShouldBe(1);
    }
}
