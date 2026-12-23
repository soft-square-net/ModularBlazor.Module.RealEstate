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

    private sealed class FakeSource(IEnumerable<JsonObject> records, Exception? failAfter = null, IEnumerable<string>? served = null) : IResoSource
    {
        public DateTimeOffset? AskedSince { get; private set; }
        public int KeyPulls { get; private set; }

        /// <summary>The keys the source serves in a full pass; all of the records' keys unless given.</summary>
        public async IAsyncEnumerable<string> PullKeysAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            KeyPulls++;
            foreach (var key in served ?? records.Select(r => (string)r["ListingKey"]!))
            {
                await Task.Yield();
                yield return key;
            }
        }

        public Task<JsonObject?> GetAsync(string key, CancellationToken ct) => Task.FromResult(records.FirstOrDefault(r => (string)r["ListingKey"]! == key));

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

    private static JsonObject WithMedia(JsonObject record, params string[] urls)
    {
        record["Media"] = new JsonArray(urls.Select((u, i) => (JsonNode)new JsonObject { ["MediaURL"] = u, ["MediaCategory"] = "Photo", ["Order"] = i + 1 }).ToArray());
        return record;
    }

    private async Task<Listing> ListingOfAsync(string title, string tenant = "acme") => (await ListingsAsync(tenant)).Single(l => l.Title == title);

    [Fact]
    public async Task PicturesAreStoredAsReferencesAndFollowTheSource()
    {
        await RunAsync(new FakeSource([WithMedia(Record("a", "2026-12-20T08:00:00Z"), "https://cdn.example/1.jpg", "https://cdn.example/2.jpg")]));
        (await ListingsAsync()).Single().Media.Select(m => m.Url).ShouldBe(["https://cdn.example/1.jpg", "https://cdn.example/2.jpg"]);
        (await ListingsAsync()).Single().Media.ShouldAllBe(m => m.AssetId == null);

        var result = await RunAsync(new FakeSource([WithMedia(Record("a", "2026-12-21T08:00:00Z"), "https://cdn.example/3.jpg")]));

        result.Updated.ShouldBe(1);                       // only the pictures changed
        (await ListingsAsync()).Single().Media.Select(m => m.Url).ShouldBe(["https://cdn.example/3.jpg"]);
    }

    [Fact]
    public async Task AFullPassTakesDownWhatTheSourceNoLongerServesAndNothingElse()
    {
        await RunAsync(new FakeSource([Record("a", "2026-12-20T08:00:00Z"), Record("b", "2026-12-20T09:00:00Z", city: "Giza"), Record("c", "2026-12-20T10:00:00Z", status: "Closed", city: "Aswan")]));
        _clock.Advance(TimeSpan.FromDays(7));
        _events.ClearReceivedCalls();

        var pass = new FakeSource([], served: ["a"]);          // b and c are gone from the source's list
        var result = await RunAsync(pass);

        result.FullPass.ShouldBeTrue();
        result.Expired.ShouldBe(1);                            // b was on the market; c was already closed
        var listings = await ListingsAsync();
        listings.Single(l => l.City == "Cairo").Status.ShouldBe(ListingStatus.Active);
        listings.Single(l => l.City == "Giza").Status.ShouldBe(ListingStatus.Expired);
        listings.Single(l => l.City == "Aswan").Status.ShouldBe(ListingStatus.Closed);
        listings.Count.ShouldBe(3);                            // never deleted
        _events.Received(1).Publish(RealEstateEvents.ListingStatusChanged, Arg.Is<ListingStatusChanged>(e => e.To == "Expired"), Arg.Any<string>());
        (await StateAsync())!.LastExpired.ShouldBe(1);
    }

    [Fact]
    public async Task ATakenDownListingComesBackWhenTheSourceServesItAgain()
    {
        var b = Record("b", "2026-12-20T09:00:00Z", city: "Giza");
        await RunAsync(new FakeSource([Record("a", "2026-12-20T08:00:00Z"), b]));
        _clock.Advance(TimeSpan.FromDays(7));
        await RunAsync(new FakeSource([], served: ["a"]));
        (await ListingsAsync()).Single(l => l.City == "Giza").Status.ShouldBe(ListingStatus.Expired);

        _clock.Advance(TimeSpan.FromDays(7));
        var result = await RunAsync(new FakeSource([b], served: ["a", "b"]));          // b is served again, unchanged

        result.Updated.ShouldBe(1);
        (await ListingsAsync()).Single(l => l.City == "Giza").Status.ShouldBe(ListingStatus.Active);
    }

    [Fact]
    public async Task AFullPassIsOnlyDoneOnceAWeekAndNeverOnAFailedRun()
    {
        var first = new FakeSource([Record("a", "2026-12-20T08:00:00Z")]);
        await RunAsync(first);
        first.KeyPulls.ShouldBe(1);                            // the first run also does the pass

        _clock.Advance(TimeSpan.FromHours(6));
        var second = new FakeSource([]);
        await RunAsync(second);
        second.KeyPulls.ShouldBe(0);

        _clock.Advance(TimeSpan.FromDays(7));
        var failing = new FakeSource([], new ImportSourceException("down"));
        (await RunAsync(failing)).Error.ShouldBe("down");
        failing.KeyPulls.ShouldBe(0);                          // the pass waits for a clean run
    }

    [Fact]
    public async Task ASourceThatServesNothingNeverEmptiesTheMarket()
    {
        await RunAsync(new FakeSource([Record("a", "2026-12-20T08:00:00Z")]));
        _clock.Advance(TimeSpan.FromDays(7));

        var result = await RunAsync(new FakeSource([], served: []));

        result.Error.ShouldNotBeNull();
        result.Expired.ShouldBe(0);
        (await ListingsAsync()).Single().Status.ShouldBe(ListingStatus.Active);
    }

    [Fact]
    public async Task AFailingSourceBacksOffAndAnotherRunHoldingTheLockIsLeftAlone()
    {
        async Task<bool> DueAsync()
        {
            await using var context = _database.For("acme");
            return await new ImportRunner(new EfRepository<Listing>(context), new EfRepository<ImportedListing>(context), new EfRepository<ImportState>(context), _events, _clock,
                NullLogger<ImportRunner>.Instance).IsDueAsync("mls", Options, Ct);
        }

        await RunAsync(new FakeSource([], new ImportSourceException("down")));
        _clock.Advance(TimeSpan.FromHours(7));                  // the interval has passed, the 1 h back-off too
        (await DueAsync()).ShouldBeTrue();
        await RunAsync(new FakeSource([], new ImportSourceException("down")));
        _clock.Advance(TimeSpan.FromHours(1.5));                // second failure: 2 h back-off, the interval (6 h) is not over either
        (await DueAsync()).ShouldBeFalse();
        (await StateAsync())!.Failures.ShouldBe(2);
        (await StateAsync())!.BackoffUntil.ShouldNotBeNull();

        _clock.Advance(TimeSpan.FromHours(7));
        await RunAsync(new FakeSource([Record("a", "2026-12-20T08:00:00Z")]));
        (await StateAsync())!.Failures.ShouldBe(0);             // a clean run ends the back-off
        (await StateAsync())!.BackoffUntil.ShouldBeNull();

        // A run that holds the lock keeps others out until it ends (or the lock runs out).
        await using (var context = _database.For("acme"))
        {
            var repo = new EfRepository<ImportState>(context);
            var state = (await repo.ListAsync(Ct)).Single();
            state.TryLock(_clock.GetUtcNow()).ShouldBeTrue();
            await repo.UpdateAsync(state, Ct);
        }
        var blocked = await RunAsync(new FakeSource([Record("z", "2026-12-25T08:00:00Z")]));
        blocked.Ran.ShouldBeFalse();
        (await ListingsAsync()).Count.ShouldBe(1);
        _clock.Advance(ImportState.LockFor + TimeSpan.FromMinutes(1));
        (await RunAsync(new FakeSource([Record("z", "2026-12-25T08:00:00Z")]))).Ran.ShouldBeTrue();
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
                l.SetMedia([new MediaInput(MediaKind.Photo, $"https://cdn.example/{title}-1.jpg"), new MediaInput(MediaKind.FloorPlan, "/files/plan.pdf", null, "Plan")], Now);
                await repo.AddAsync(l, Ct);
            }
        }
        ResoPage feed;
        await using (var context = _database.For("agency"))
        {
            var result = await new GetResoPropertiesHandler(new EfRepository<Listing>(context), new EfRepository<AgentProfile>(context)).Handle(new GetResoPropertiesQuery(new ResoOptions(Expand: "Media")), Ct);
            feed = result.Value;
        }
        feed.Items.Count.ShouldBe(2);

        var run = await RunAsync(new FakeSource(feed.Items), tenant: "portal");
        run.Skipped.ShouldBe(0);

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
            copy.Media.Select(m => (m.Kind, m.Url)).ShouldBe(source.Media.OrderBy(m => m.SortOrder)
                .Select(m => (m.Kind, m.Url.StartsWith('/') ? "https://mls.example" + m.Url : m.Url)));   // a path is read against the source's host
            copy.ListAgentKey.ShouldBe("svc-importer");                  // the source's agent is not carried over
            copy.ListingKey.ShouldNotBe(source.ListingKey);
        }
        // Importing the same feed again changes nothing.
        (await RunAsync(new FakeSource(feed.Items), tenant: "portal")).Unchanged.ShouldBe(2);
    }
}
