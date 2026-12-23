using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using soft.square.net.WebApi.Contracts.Files;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Modules.RealEstate.Core.ImportAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.UseCases;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Import;

namespace soft.square.net.WebApi.Modules.RealEstate.IntegrationTests.Data;

/// <summary>The picture copy (phase P5) against a real database (SQLite): copies, shared files, failures, withdrawal, and an updated record.</summary>
public sealed class PictureCopyOnDatabase : IDisposable
{
    private const string Source = "agency:cairo-homes";
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly byte[] Jpeg1 = [0xFF, 0xD8, 0xFF, 0xE0, 1, 1, 1];
    private static readonly byte[] Jpeg2 = [0xFF, 0xD8, 0xFF, 0xE0, 2, 2, 2];
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 9];

    private readonly RealEstateDatabase _database = new();
    private readonly IIntegrationEvents _events = Substitute.For<IIntegrationEvents>();
    private readonly TestClock _clock = new(Now);
    private readonly FakeFetcher _fetcher = new();
    private readonly FakeIngest _ingest = new();
    private readonly PictureOptions _limits = new();

    public void Dispose() => _database.Dispose();

    private sealed class FakeFetcher : IPictureFetcher
    {
        public Dictionary<string, PictureFetch> Answers { get; } = [];
        public List<string> Asked { get; } = [];

        public Task<PictureFetch> FetchAsync(Uri url, long maxBytes, TimeSpan timeout, CancellationToken ct)
        {
            Asked.Add(url.ToString());
            return Task.FromResult(Answers.TryGetValue(url.ToString(), out var answer) ? answer : new PictureFetch(null, "the server answered 500"));
        }
    }

    private sealed class FakeIngest : IFileIngest
    {
        public List<FileIngestRequest> Stored { get; } = [];
        public List<string> Deleted { get; } = [];
        public FileIngestOutcome Mode { get; set; } = FileIngestOutcome.Done;

        public async Task<FileIngestResult> StoreAsync(FileIngestRequest request, CancellationToken ct = default)
        {
            if (Mode != FileIngestOutcome.Done) return new(Mode, Problem: Mode == FileIngestOutcome.Rejected ? "no" : null);
            using var all = new MemoryStream();
            await request.Content.CopyToAsync(all, ct);
            var sha = Convert.ToHexStringLower(SHA256.HashData(all.ToArray()));
            Stored.Add(request);
            var id = "asset-" + Stored.Count;
            return new(FileIngestOutcome.Done, new StoredFile(id, $"/api/storage/public/acme/{id}/{request.FileName}", all.Length, sha));
        }

        public Task<FileIngestOutcome> DeleteAsync(string assetId, CancellationToken ct = default)
        {
            Deleted.Add(assetId);
            return Task.FromResult(FileIngestOutcome.Done);
        }
    }

    private PictureCopier Copier(EfRepository<Listing> listings, EfRepository<ImportState> states, bool withStorage = true)
    {
        var monitor = Substitute.For<IOptionsMonitor<ImportOptions>>();
        monitor.CurrentValue.Returns(new ImportOptions { Pictures = _limits });
        return new PictureCopier(listings, states, _fetcher, _events, monitor, _clock, NullLogger<PictureCopier>.Instance, withStorage ? _ingest : null);
    }

    private sealed class Feed(IEnumerable<JsonObject> records) : IResoSource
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

    private static readonly ImportSourceOptions Options = new() { BaseUrl = "https://feed.agency.example/reso", Tenant = "acme", ListAgentUserId = "svc", DefaultCurrency = "EGP" };

    private static JsonObject Record(string key, string modified, params string[] photos) => new()
    {
        ["ListingKey"] = key, ["StandardStatus"] = "Active", ["ListPrice"] = 1_000_000m, ["PropertyType"] = "Residential", ["PropertySubType"] = "Apartment",
        ["City"] = "Cairo", ["Country"] = "EG", ["BedroomsTotal"] = 2, ["ModificationTimestamp"] = modified,
        ["Media"] = new JsonArray([.. photos.Select((u, i) => (JsonNode)new JsonObject { ["MediaURL"] = u, ["MediaCategory"] = "Photo", ["Order"] = i })])
    };

    private async Task ImportAsync(params JsonObject[] records)
    {
        await using var context = _database.For("acme");
        var states = new EfRepository<ImportState>(context);
        var listings = new EfRepository<Listing>(context);
        var runner = new ImportRunner(listings, new EfRepository<ImportedListing>(context), states, _events, _clock, NullLogger<ImportRunner>.Instance, Copier(listings, states));
        (await runner.RunAsync(Source, Options, new Feed(records), Ct)).Error.ShouldBeNull();
    }

    private async Task<PictureCopyResult> CopyAsync(bool withStorage = true)
    {
        await using var context = _database.For("acme");
        var listings = new EfRepository<Listing>(context);
        return await Copier(listings, new EfRepository<ImportState>(context), withStorage).CopyAsync(Source, Ct);
    }

    private async Task<List<Listing>> ListingsAsync()
    {
        await using var context = _database.For("acme");
        var repo = new EfRepository<Listing>(context);
        var all = new List<Listing>();
        foreach (var l in await repo.ListAsync(Ct)) all.Add((await repo.FirstOrDefaultAsync(new ListingByIdSpec(l.Id), Ct))!);
        return all.OrderBy(l => l.Id).ToList();
    }

    private void Serve(string url, byte[] bytes) => _fetcher.Answers[url] = new PictureFetch(bytes);

    [Fact]
    public async Task APassCopiesEachPhotoOnceAndTheSamePictureIsOneFile()
    {
        await ImportAsync(Record("a", "2026-12-20T08:00:00Z", "https://cdn.example/1.jpg", "https://cdn.example/2.jpg"),
            Record("b", "2026-12-21T08:00:00Z", "https://cdn.example/1b.jpg")); // 1b has the same bytes as 1
        Serve("https://cdn.example/1.jpg", Jpeg1);
        Serve("https://cdn.example/2.jpg", Jpeg2);
        Serve("https://cdn.example/1b.jpg", Jpeg1);

        var result = await CopyAsync();

        (result.Copied, result.Failed, result.Skipped, result.Available).ShouldBe((3, 0, 0, true));
        _ingest.Stored.Count.ShouldBe(2); // three photos, two different pictures
        var listings = await ListingsAsync();
        listings.SelectMany(l => l.Media).ShouldAllBe(m => m.IsCopy && m.Url.StartsWith("/api/storage/public/acme/") && m.ContentHash!.Length == 64);
        listings[0].Media[0].AssetId.ShouldBe(listings[1].Media[0].AssetId);
        listings[0].Media[0].SourceUrl.ShouldBe("https://cdn.example/1.jpg");
        _events.Received(4).Publish(RealEstateEvents.ListingChanged, Arg.Any<ListingChanged>(), Arg.Any<string>()); // two imported, two changed by their copies
        _ingest.Stored[0].Owner.ShouldBe("realestate");
        _ingest.Stored[0].Folder.ShouldBe("agencies/cairo-homes");

        // A second pass has nothing to do and does not ask the agency again.
        _fetcher.Asked.Clear();
        (await CopyAsync()).Copied.ShouldBe(0);
        _fetcher.Asked.ShouldBeEmpty();
    }

    [Fact]
    public async Task APictureThatFailsStaysAHotlinkAndIsGivenUpAfterThreeTries()
    {
        await ImportAsync(Record("a", "2026-12-20T08:00:00Z", "https://cdn.example/1.jpg", "https://cdn.example/2.jpg"));
        Serve("https://cdn.example/2.jpg", Jpeg2); // the first is not served: the agency's server answers 500

        var first = await CopyAsync();
        first.Copied.ShouldBe(1);
        first.Failed.ShouldBe(1);
        await CopyAsync();
        await CopyAsync();
        _fetcher.Asked.Count(u => u.EndsWith("1.jpg")).ShouldBe(3);
        await CopyAsync();
        _fetcher.Asked.Count(u => u.EndsWith("1.jpg")).ShouldBe(3); // no fourth try

        var listing = (await ListingsAsync()).Single();
        listing.Media[0].Url.ShouldBe("https://cdn.example/1.jpg");
        listing.Media[0].IsCopy.ShouldBeFalse();
        listing.Media[1].IsCopy.ShouldBeTrue();
        listing.Status.ShouldBe(ListingStatus.Active); // a picture never fails the record
    }

    [Fact]
    public async Task SomethingThatIsNotAPictureOrIsTooBigIsGivenUpAtOnce()
    {
        await ImportAsync(Record("a", "2026-12-20T08:00:00Z", "https://cdn.example/page.jpg", "https://cdn.example/huge.jpg", "https://cdn.example/ok.png"));
        Serve("https://cdn.example/page.jpg", "<html>not a picture</html>"u8.ToArray());
        _fetcher.Answers["https://cdn.example/huge.jpg"] = new PictureFetch(null, "the picture is too big", Final: true);
        Serve("https://cdn.example/ok.png", Png);

        var result = await CopyAsync();

        (result.Copied, result.Skipped, result.Failed).ShouldBe((1, 2, 0));
        await CopyAsync();
        _fetcher.Asked.Count(u => u.EndsWith("page.jpg")).ShouldBe(1);
        _ingest.Stored.Single().FileName.ShouldEndWith(".png");
    }

    [Fact]
    public async Task WithoutAFileStoreNothingIsTriedAndNothingIsLost()
    {
        await ImportAsync(Record("a", "2026-12-20T08:00:00Z", "https://cdn.example/1.jpg"));
        Serve("https://cdn.example/1.jpg", Jpeg1);

        var result = await CopyAsync(withStorage: false);

        result.Available.ShouldBeFalse();
        _fetcher.Asked.ShouldBeEmpty();
        (await ListingsAsync()).Single().Media[0].Url.ShouldBe("https://cdn.example/1.jpg");

        // Storage answering "no storage here" is the same: no try is counted.
        _ingest.Mode = FileIngestOutcome.NoStorage;
        (await CopyAsync()).Available.ShouldBeFalse();
        (await ListingsAsync()).Single().Media[0].CopyTries.ShouldBe(0);
    }

    [Fact]
    public async Task TheBudgetOfAPassLeavesTheRestForTheNext()
    {
        await ImportAsync(Record("a", "2026-12-20T08:00:00Z", "https://cdn.example/1.jpg", "https://cdn.example/2.jpg"));
        Serve("https://cdn.example/1.jpg", Jpeg1);
        Serve("https://cdn.example/2.jpg", Jpeg2);
        _limits.PassBudgetBytes = Jpeg1.Length; // exactly the first picture

        var first = await CopyAsync();
        first.Copied.ShouldBe(1);
        first.MoreToDo.ShouldBeTrue();
        (await CopyAsync()).Copied.ShouldBe(1);
        (await ListingsAsync()).Single().Media.ShouldAllBe(m => m.IsCopy);
    }

    [Fact]
    public async Task WithdrawingBringsBackTheAgencysAddressAndDeletesAFileOnlyWhenNoListingUsesIt()
    {
        await ImportAsync(Record("a", "2026-12-20T08:00:00Z", "https://cdn.example/1.jpg"), Record("b", "2026-12-21T08:00:00Z", "https://cdn.example/1b.jpg"));
        Serve("https://cdn.example/1.jpg", Jpeg1);
        Serve("https://cdn.example/1b.jpg", Jpeg1); // one file, two listings
        await CopyAsync();
        _ingest.Stored.Count.ShouldBe(1);

        await using (var context = _database.For("acme"))
        {
            var copier = Copier(new EfRepository<Listing>(context), new EfRepository<ImportState>(context));
            (await copier.RemoveCopiesAsync(Source, 1, Ct)).ShouldBeTrue(); // one listing done, one left
        }
        _ingest.Deleted.ShouldBeEmpty(); // the other listing still shows the file

        await using (var context = _database.For("acme"))
        {
            var copier = Copier(new EfRepository<Listing>(context), new EfRepository<ImportState>(context));
            (await copier.RemoveCopiesAsync(Source, 1, Ct)).ShouldBeFalse();
        }
        _ingest.Deleted.ShouldBe(["asset-1"]);
        (await ListingsAsync()).SelectMany(l => l.Media).ShouldAllBe(m => !m.IsCopy && m.Url.StartsWith("https://cdn.example/"));
    }

    [Fact]
    public async Task AnUpdatedRecordKeepsTheCopyOfAPhotoItStillHasAndDeletesTheOneItDropped()
    {
        await ImportAsync(Record("a", "2026-12-20T08:00:00Z", "https://cdn.example/1.jpg", "https://cdn.example/2.jpg"));
        Serve("https://cdn.example/1.jpg", Jpeg1);
        Serve("https://cdn.example/2.jpg", Jpeg2);
        await CopyAsync();
        var before = (await ListingsAsync()).Single();
        var keptAsset = before.Media[0].AssetId;
        var droppedAsset = before.Media[1].AssetId;
        _fetcher.Asked.Clear();

        await ImportAsync(Record("a", "2026-12-22T08:00:00Z", "https://cdn.example/1.jpg"));

        _ingest.Deleted.ShouldBe([droppedAsset!]);
        var after = (await ListingsAsync()).Single();
        after.Media.Count.ShouldBe(1);
        after.Media[0].IsCopy.ShouldBeTrue();
        after.Media[0].AssetId.ShouldBe(keptAsset);
        (await CopyAsync()).Copied.ShouldBe(0);
        _fetcher.Asked.ShouldBeEmpty(); // not fetched again
    }

    [Fact]
    public async Task AListingThatLeavesTheFeedGivesUpItsCopies()
    {
        await ImportAsync(Record("a", "2026-12-20T08:00:00Z", "https://cdn.example/1.jpg"));
        Serve("https://cdn.example/1.jpg", Jpeg1);
        await CopyAsync();

        await using (var context = _database.For("acme"))
        {
            var listings = new EfRepository<Listing>(context);
            var runner = new ImportRunner(listings, new EfRepository<ImportedListing>(context), new EfRepository<ImportState>(context), _events, _clock, NullLogger<ImportRunner>.Instance,
                Copier(listings, new EfRepository<ImportState>(context)));
            (await runner.TakeDownSourceAsync(Source, 10, Ct)).ShouldBeFalse();
        }

        _ingest.Deleted.ShouldBe(["asset-1"]);
        var listing = (await ListingsAsync()).Single();
        listing.Status.ShouldBe(ListingStatus.Expired);
        listing.Media[0].Url.ShouldBe("https://cdn.example/1.jpg");
    }

    [Fact]
    public async Task ThePassIsReportedOnTheImportState()
    {
        await ImportAsync(Record("a", "2026-12-20T08:00:00Z", "https://cdn.example/1.jpg", "https://cdn.example/2.jpg"));
        Serve("https://cdn.example/1.jpg", Jpeg1);

        await CopyAsync();

        await using var context = _database.For("acme");
        var state = (await new EfRepository<ImportState>(context).ListAsync(Ct)).Single(s => s.SourceName == Source);
        (state.PicturesCopied, state.PicturesFailed, state.PicturesSkipped).ShouldBe((1, 1, 0));
        state.PicturesAt.ShouldBe(Now);
    }
}
