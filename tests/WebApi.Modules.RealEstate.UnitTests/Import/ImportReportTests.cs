using Microsoft.Extensions.Options;
using NSubstitute;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.RealEstate.Core.ImportAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ImportAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Import;

namespace soft.square.net.WebApi.Modules.RealEstate.UnitTests.Import;

/// <summary>The report of the import sources: this tenant's only, and nothing secret.</summary>
public sealed class ImportReportTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);

    private readonly IReadRepository<ImportState> _states = Substitute.For<IReadRepository<ImportState>>();
    private readonly IReadRepository<ImportedListing> _rows = Substitute.For<IReadRepository<ImportedListing>>();
    private readonly ITenantContext _tenant = Substitute.For<ITenantContext>();

    public ImportReportTests() =>
        _rows.ListAsync(Arg.Any<Ardalis.Specification.ISpecification<ImportedListing>>(), Arg.Any<CancellationToken>()).Returns(new List<ImportedListing>());

    private async Task<ImportReport> ReportAsync(string? tenantId, ImportOptions options)
    {
        _tenant.Tenant.Returns(tenantId is null ? null : new TenantInfo(tenantId, tenantId, TenantStatus.Active, [], "db", "db"));
        var monitor = Substitute.For<IOptionsMonitor<ImportOptions>>();
        monitor.CurrentValue.Returns(options);
        var result = await new GetImportReportHandler(monitor, _tenant, _states, _rows, new TestClock(Now)).Handle(new GetImportReportQuery(), Ct);
        return result.Value;
    }

    private static ImportSourceOptions Source(string tenant, bool enabled = true) => new()
    {
        Enabled = enabled, BaseUrl = "https://mls.example/secret-path/reso", TokenUrl = "https://id.example/token", ClientId = "importer", ClientSecret = "s3cret-value",
        Tenant = tenant, ListAgentUserId = "svc"
    };

    [Fact]
    public async Task OnlyTheTenantsOwnSourcesAreListedWithTheirHostAndNoSecret()
    {
        var options = new ImportOptions { Sources = { ["mine"] = Source("acme"), ["theirs"] = Source("globex"), ["off"] = Source("acme", enabled: false) } };

        var report = await ReportAsync("acme", options);

        report.Sources.Select(s => s.Name).ShouldBe(["mine", "off"]);
        report.Sources[0].Host.ShouldBe("mls.example");
        report.Sources[1].Enabled.ShouldBeFalse();
        var json = System.Text.Json.JsonSerializer.Serialize(report);
        json.ShouldNotContain("s3cret-value");
        json.ShouldNotContain("secret-path");
        json.ShouldNotContain("importer");
    }

    [Fact]
    public async Task ARequestWithoutATenantSeesNothing() =>
        (await ReportAsync(null, new ImportOptions { Sources = { ["mine"] = Source("acme") } })).Sources.ShouldBeEmpty();

    [Fact]
    public async Task ASourceWithBadSettingsSaysWhatIsWrongAndTheStateShowsTheLastRun()
    {
        var bad = Source("acme");
        bad.BaseUrl = "http://mls.example/reso";
        var state = ImportState.For("mine");
        state.TryLock(Now.AddHours(-3));
        state.Finished(Now.AddHours(-2), Now.AddDays(-1), 3, 2, 1, "The source answered HTTP 503.", expired: 4, fullPass: true, skipReasons: ["a: no PropertyType", "b: no city"]);
        _states.FirstOrDefaultAsync(Arg.Any<ImportStateBySourceSpec>(), Arg.Any<CancellationToken>()).Returns(state);

        var s = (await ReportAsync("acme", new ImportOptions { Sources = { ["mine"] = bad } })).Sources.Single();

        s.SettingsProblem.ShouldNotBeNull();
        (s.Created, s.Updated, s.Skipped, s.Expired).ShouldBe((3, 2, 1, 4));
        s.LastError.ShouldBe("The source answered HTTP 503.");
        s.SkipReasons.ShouldBe(["a: no PropertyType", "b: no city"]);
        s.Failures.ShouldBe(1);
        s.BackoffUntil.ShouldBeNull();          // the 1 h back-off after the failure is already over: not shown as waiting
        s.Running.ShouldBeFalse();
    }
}

public sealed class ImportStateRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(3, 4)]
    [InlineData(4, 8)]
    [InlineData(5, 16)]
    [InlineData(6, 24)]
    [InlineData(40, 24)]
    public void BackOffDoublesFromAnHourUpToADay(int failures, int hours) => ImportState.BackoffAfter(failures).ShouldBe(TimeSpan.FromHours(hours));

    [Fact]
    public void AFailureStartsTheBackOffACleanRunEndsItAndTheLockIsReleased()
    {
        var s = ImportState.For("mls");
        s.TryLock(Now).ShouldBeTrue();
        s.TryLock(Now.AddMinutes(1)).ShouldBeFalse();
        s.Finished(Now.AddMinutes(2), null, 0, 0, 0, "down");
        s.IsLocked(Now.AddMinutes(3)).ShouldBeFalse();
        s.IsBackingOff(Now.AddMinutes(30)).ShouldBeTrue();
        s.IsBackingOff(Now.AddHours(2)).ShouldBeFalse();

        s.Finished(Now.AddHours(3), null, 1, 0, 0, null);

        (s.Failures, s.BackoffUntil).ShouldBe((0, null));
    }

    [Fact]
    public void ALockAbandonedByACrashRunsOut()
    {
        var s = ImportState.For("mls");
        s.TryLock(Now).ShouldBeTrue();

        s.TryLock(Now + ImportState.LockFor + TimeSpan.FromSeconds(1)).ShouldBeTrue();
    }

    [Fact]
    public void SkipReasonsAreKeptShortAndTheFullPassIsRemembered()
    {
        var s = ImportState.For("mls");
        s.FullPassDue(Now).ShouldBeTrue();

        s.Finished(Now, null, 0, 0, 1, null, fullPass: true, skipReasons: [new string('x', 5000)]);

        s.LastSkipReasons!.Length.ShouldBe(ImportState.ReasonsLength);
        s.FullPassDue(Now.AddDays(6)).ShouldBeFalse();
        s.FullPassDue(Now.AddDays(7)).ShouldBeTrue();
    }
}
