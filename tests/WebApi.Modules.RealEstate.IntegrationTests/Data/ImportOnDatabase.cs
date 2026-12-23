using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Modules.RealEstate.Core.AgentAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ImportAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.UseCases;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Import;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Reso;

namespace soft.square.net.WebApi.Modules.RealEstate.IntegrationTests.Data;

/// <summary>The importer against a real database (SQLite): create, update, leave alone, skip, resume, and a round trip through this module's own RESO feed.</summary>
public sealed class ImportOnDatabase : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly RealEstateDatabase _database = new();
    private readonly IIntegrationEvents _events = Substitute.For<IIntegrationEvents>();
    private readonly TestClock _clock = new(Now);

    public void Dispose() => _database.Dispose();

    private sealed class FakeSource(IEnumerable<JsonObject> records, Exception? failAfter = null) : IResoSource
    {
        public DateTimeOffset? AskedSince { get; private set; }

        public async IAsyncEnumerable<JsonObject> PullAsync(DateTimeOffset? since, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            AskedSince = since;
            foreach (var r in records.Where(r => since is null || DateTimeOffset.Parse((string)r["ModificationTimestamp"]!, null, System.Globalization.DateTimeStyles.AssumeUniversal) >= since))
            {
                await Task.Yield();
                yield return r;
            }
            if (failAfter is not null) throw failAfter;
        }

        public void Dispose() { }
    }

    private static readonly ImportSourceOptions Options = new() { BaseUrl = "https://mls.example/reso", Tenant = "acme", ListAgentUserId = "svc-importer", DefaultCurrency = "EGP" };

    private static JsonObject Record(string key, string modified, decimal price = 1_000_000m, string status = "Active", string city = "Cairo", string? type = "Residential") => new()
    {
        ["ListingKey"] = key, ["StandardStatus"] = status, ["ListPrice"] = price, ["PropertyType"] = type, ["PropertySubType"] = "Apartment",
        ["City"] = city, ["Country"] = "EG", ["BedroomsTotal"] = 2, ["ModificationTimestamp"] = modified
    };

    private async Task<ImportRunResult> RunAsync(IResoSource source, string tenant = "acme", string name = "mls")
    {
        await using var context = _database.For(tenant);
        var runner = new ImportRunner(new EfRepository<Listing>(context), new EfRepository<ImportedListing>(context), new EfRepository<ImportState>(context), _events, _clock,
            NullLogger<ImportRunner>.Instance);
        return await runner.RunAsync(name, Options, source, Ct);
    }

    private async Task<List<Listing>> ListingsAsync(string tenant = "acme")
    {
        await using var context = _database.For(tenant);
        var repo = new EfRepository<Listing>(context);
        var all = await repo.ListAsync(Ct);
        var full = new List<Listing>();
        foreach (var l in all) full.Add((await repo.FirstOrDefaultAsync(new ListingByIdSpec(l.Id), Ct))!);
        return full;
    }

    private async Task<ImportState?> StateAsync(string name = "mls", string tenant = "acme")
    {
        await using var context = _database.For(tenant);
        return (await new EfRepository<ImportState>(context).ListAsync(Ct)).SingleOrDefault(s => s.SourceName == name);
    }

    [Fact]
    public async Task ARunCreatesListingsMarkedImportedAndRemembersWhereItGot()
    {
        var result = await RunAsync(new FakeSource([Record("a", "2026-12-20T08:00:00Z"), Record("b", "2026-12-21T08:00:00Z", status: "Coming Soon")]));

        result.Created.ShouldBe(2);
        result.Error.ShouldBeNull();
        var listings = await ListingsAsync();
        listings.ShouldAllBe(l => l.Origin == ListingOrigin.Imported && l.ListAgentKey == "svc-importer");
        listings.Select(l => l.Status).ShouldBe([ListingStatus.Active, ListingStatus.ComingSoon], ignoreOrder: true);
        var state = await StateAsync();
        state!.Watermark.ShouldBe(new DateTimeOffset(2026, 12, 21, 8, 0, 0, TimeSpan.Zero));
        (state.LastCreated, state.LastUpdated, state.LastSkipped, state.LastError).ShouldBe((2, 0, 0, null));
        _events.Received(2).Publish(RealEstateEvents.ListingChanged, Arg.Any<ListingChanged>(), Arg.Any<string>());
    }

    [Fact]
    public async Task ASecondRunUpdatesWhatChangedAndLeavesTheRestAloneWithoutDuplicates()
    {
        await RunAsync(new FakeSource([Record("a", "2026-12-20T08:00:00Z"), Record("b", "2026-12-21T08:00:00Z")]));
        _clock.Advance(TimeSpan.FromHours(6));

        var source = new FakeSource([Record("a", "2026-12-20T08:00:00Z"), Record("b", "2026-12-22T08:00:00Z", price: 900_000m), Record("c", "2026-12-22T09:00:00Z")]);
        var result = await RunAsync(source);

        source.AskedSince.ShouldBe(new DateTimeOffset(2026, 12, 21, 8, 0, 0, TimeSpan.Zero));   // the watermark of the first run
        (result.Created, result.Updated).ShouldBe((1, 1));
        result.Unchanged.ShouldBe(0);                                                            // "a" is older than the watermark and not asked for
        var listings = await ListingsAsync();
        listings.Count.ShouldBe(3);
        listings.Single(l => l.Title.Contains("Cairo") && l.ListPrice == 900_000m).PriceHistory.Count.ShouldBe(2);
    }

    [Fact]
    public async Task ARecordThatComesAgainUnchangedIsNotWritten()
    {
        await RunAsync(new FakeSource([Record("a", "2026-12-20T08:00:00Z")]));
        var version = (await ListingsAsync()).Single().Version;

        var result = await RunAsync(new FakeSource([Record("a", "2026-12-20T08:00:00Z")]));        // same timestamp: ge includes it again

        (result.Created, result.Updated, result.Unchanged).ShouldBe((0, 0, 1));
        (await ListingsAsync()).Single().Version.ShouldBe(version);
    }

    [Fact]
    public async Task ARecordThatLeavesTheMarketIsUpdatedToItsStatusNotDeleted()
    {
        await RunAsync(new FakeSource([Record("a", "2026-12-20T08:00:00Z")]));

        await RunAsync(new FakeSource([Record("a", "2026-12-22T08:00:00Z", status: "Closed")]));

        (await ListingsAsync()).Single().Status.ShouldBe(ListingStatus.Closed);
    }

    [Fact]
    public async Task ARecordThisModuleCannotTakeIsSkippedAndTheRunGoesOn()
    {
        var result = await RunAsync(new FakeSource([
            Record("bad-status", "2026-12-20T08:00:00Z", status: "Draft"),
            Record("no-type", "2026-12-20T09:00:00Z", type: null),
            Record("no-city", "2026-12-20T10:00:00Z", city: ""),                                   // on the market without a city: refused by the listing's own rule
            Record("good", "2026-12-20T11:00:00Z")]));

        (result.Created, result.Skipped).ShouldBe((1, 3));
        result.SkipReasons.Count.ShouldBe(3);
        (await StateAsync())!.Watermark.ShouldBe(new DateTimeOffset(2026, 12, 20, 11, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public async Task ASourceThatFailsHalfWayKeepsWhatWasDoneAndTheNextRunContinues()
    {
        var failing = new FakeSource([Record("a", "2026-12-20T08:00:00Z"), Record("b", "2026-12-21T08:00:00Z")], new ImportSourceException("The source answered HTTP 503."));

        var result = await RunAsync(failing);

        result.Error.ShouldBe("The source answered HTTP 503.");
        result.Created.ShouldBe(2);
        var state = await StateAsync();
        state!.LastError.ShouldBe("The source answered HTTP 503.");
        state.Watermark.ShouldBe(new DateTimeOffset(2026, 12, 21, 8, 0, 0, TimeSpan.Zero));

        var next = await RunAsync(new FakeSource([Record("b", "2026-12-21T08:00:00Z"), Record("c", "2026-12-22T08:00:00Z")]));
        (next.Created, next.Unchanged, next.Error).ShouldBe((1, 1, null));
        (await ListingsAsync()).Count.ShouldBe(3);
    }

    [Fact]
    public async Task TwoSourcesOrTwoTenantsNeverMixTheirRecords()
    {
        await RunAsync(new FakeSource([Record("same-key", "2026-12-20T08:00:00Z")]), name: "mls-one");
        await RunAsync(new FakeSource([Record("same-key", "2026-12-20T08:00:00Z")]), name: "mls-two");
        await RunAsync(new FakeSource([Record("same-key", "2026-12-20T08:00:00Z")]), tenant: "globex", name: "mls-one");

        (await ListingsAsync()).Count.ShouldBe(2);                  // one per source in acme
        (await ListingsAsync("globex")).Count.ShouldBe(1);
        (await StateAsync("mls-two"))!.Watermark.ShouldNotBeNull();
        (await StateAsync("mls-one", "globex"))!.Watermark.ShouldNotBeNull();
    }

    [Fact]
    public async Task ASourceIsDueUntilItsIntervalHasPassed()
    {
        async Task<bool> DueAsync()
        {
            await using var context = _database.For("acme");
            return await new ImportRunner(new EfRepository<Listing>(context), new EfRepository<ImportedListing>(context), new EfRepository<ImportState>(context), _events, _clock,
                NullLogger<ImportRunner>.Instance).IsDueAsync("mls", Options, Ct);
        }

        (await DueAsync()).ShouldBeTrue();
        await RunAsync(new FakeSource([]));
        (await DueAsync()).ShouldBeFalse();
        _clock.Advance(TimeSpan.FromHours(6));
        (await DueAsync()).ShouldBeTrue();
    }

    [Fact]
    public async Task WhatOneTenantServesAnotherTenantImportsAndTheRecordsMatch()
    {
        // Tenant "agency" lists on its own feed; tenant "portal" imports from it, the way a real source would be read (the same JSON the feed writes).
        await using (var context = _database.For("agency"))
        {
            var repo = new EfRepository<Listing>(context);
            foreach (var (title, price, city, purpose, beds) in new[] { ("a", 1_500_000m, "Cairo", ListingPurpose.ForSale, 3), ("b", 12_000m, "Giza", ListingPurpose.ForRent, 2) })
            {
                var l = Listing.Create("agent-1", new ListingDetails(title, purpose, "Residential", "Apartment", price, "EGP", BedroomsTotal: beds, LivingArea: 140m,
                    Country: "EG", City: city, UnparsedAddress: "1 Nile St", Latitude: 30.01m, Longitude: 31.43m, PublicRemarks: "Nice", Furnished: true), Now);
                l.ChangeStatus(ListingStatus.Active, null, Now);
                await repo.AddAsync(l, Ct);
            }
        }
        ResoPage feed;
        await using (var context = _database.For("agency"))
        {
            var result = await new GetResoPropertiesHandler(new EfRepository<Listing>(context), new EfRepository<AgentProfile>(context)).Handle(new GetResoPropertiesQuery(new ResoOptions()), Ct);
            feed = result.Value;
        }
        feed.Items.Count.ShouldBe(2);

        var run = await RunAsync(new FakeSource(feed.Items), tenant: "portal");

        (run.Created, run.Skipped).ShouldBe((2, 0));
        var imported = await ListingsAsync("portal");
        var exported = await ListingsAsync("agency");
        foreach (var source in exported)
        {
            var copy = imported.Single(i => i.City == source.City);
            copy.Origin.ShouldBe(ListingOrigin.Imported);
            copy.Status.ShouldBe(source.Status);
            copy.Purpose.ShouldBe(source.Purpose);
            copy.ListPrice.ShouldBe(source.ListPrice);
            copy.Currency.ShouldBe(source.Currency);
            copy.BedroomsTotal.ShouldBe(source.BedroomsTotal);
            copy.LivingArea.ShouldBe(source.LivingArea);
            copy.Furnished.ShouldBe(source.Furnished);
            copy.Country.ShouldBe(source.Country);
            copy.UnparsedAddress.ShouldBe(source.UnparsedAddress);
            copy.Latitude.ShouldBe(source.Latitude);
            copy.PublicRemarks.ShouldBe(source.PublicRemarks);
            copy.ListAgentKey.ShouldBe("svc-importer");                  // the source's agent is not carried over
            copy.ListingKey.ShouldNotBe(source.ListingKey);
        }
        // Importing the same feed again changes nothing.
        (await RunAsync(new FakeSource(feed.Items), tenant: "portal")).Unchanged.ShouldBe(2);
    }
}
