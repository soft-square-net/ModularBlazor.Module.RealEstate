using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;

namespace soft.square.net.WebApi.Modules.RealEstate.UnitTests.Import;

/// <summary>An imported listing belongs to its source: only the importer changes it.</summary>
public sealed class ListingImportRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);
    private static ListingDetails Details(decimal price = 1_000_000m) =>
        new("Apartment - Cairo", ListingPurpose.ForSale, "Residential", "Apartment", price, "EGP", Country: "EG", City: "Cairo");

    [Fact]
    public void AnImportedListingTakesTheStatusOfItsSourceAndIsMarkedImported()
    {
        var l = Listing.Import("svc", Details(), ListingStatus.Active, Now);

        l.Origin.ShouldBe(ListingOrigin.Imported);
        l.Status.ShouldBe(ListingStatus.Active);
        l.OnMarketDate.ShouldBe(Now);
        l.ListAgentKey.ShouldBe("svc");
    }

    [Fact]
    public void TheImporterUpdatesItAndAChangedPriceIsRemembered()
    {
        var l = Listing.Import("svc", Details(), ListingStatus.Active, Now);

        l.ApplyImport(Details(900_000m), ListingStatus.Pending, Now.AddHours(1));

        l.ListPrice.ShouldBe(900_000m);
        l.OriginalListPrice.ShouldBe(1_000_000m);
        l.Status.ShouldBe(ListingStatus.Pending);
        l.PriceHistory.Count.ShouldBe(2);
        l.Version.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void NobodyElseChangesAnImportedListing()
    {
        var l = Listing.Import("svc", Details(), ListingStatus.Active, Now);

        Should.Throw<DomainException>(() => l.Edit(Details(1m), "agent-1", Now));
        Should.Throw<DomainException>(() => l.ChangeStatus(ListingStatus.Hold, null, Now));
        Should.Throw<DomainException>(() => l.SetMedia([], Now));
        Should.Throw<DomainException>(() => l.SetUnit(null, null, Now));
        Should.Throw<DomainException>(() => l.Feature(Now.AddDays(1), false, Now));
    }

    [Fact]
    public void ASourceCannotGiveADraftStatusOrAnIncompleteListingTheMarket()
    {
        Should.Throw<DomainException>(() => Listing.Import("svc", Details(), ListingStatus.Draft, Now));
        Should.Throw<DomainException>(() => Listing.Import("svc", Details() with { City = null }, ListingStatus.Active, Now));
        Listing.Import("svc", Details() with { City = null }, ListingStatus.Closed, Now).Status.ShouldBe(ListingStatus.Closed); // history needs no city
    }

    [Fact]
    public void ALocalListingIsNotTheImportersToChange()
    {
        var local = Listing.Create("agent-1", Details(), Now);

        local.Origin.ShouldBe(ListingOrigin.Local);
        Should.Throw<DomainException>(() => local.ApplyImport(Details(), ListingStatus.Active, Now));
    }
}

/// <summary>Pictures and taking down for imported listings.</summary>
public sealed class ListingImportMediaAndTakeDownTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);
    private static ListingDetails Details() => new("Apartment - Cairo", ListingPurpose.ForSale, "Residential", "Apartment", 1_000_000m, "EGP", Country: "EG", City: "Cairo");
    private static MediaInput Photo(string name) => new(MediaKind.Photo, $"https://cdn.example/{name}.jpg");

    [Fact]
    public void AnImportedListingHasTheSourcesPicturesAndTheImporterReplacesThem()
    {
        var l = Listing.Import("svc", Details(), ListingStatus.Active, Now, [Photo("a"), Photo("b")]);
        l.Media.Select(m => m.Url).ShouldBe(["https://cdn.example/a.jpg", "https://cdn.example/b.jpg"]);

        l.ApplyImport(Details(), ListingStatus.Active, Now.AddHours(1), [Photo("c")]);

        l.Media.Select(m => m.Url).ShouldBe(["https://cdn.example/c.jpg"]);
        l.Version.ShouldBe(2);                         // one write, one version: the pictures do not count twice
    }

    [Fact]
    public void ASourceClosedListingStillTakesItsPictures() =>
        Listing.Import("svc", Details(), ListingStatus.Closed, Now, [Photo("a")]).Media.Count.ShouldBe(1);

    [Fact]
    public void TakingDownMovesAnOnMarketListingToExpiredAndOnlyThat()
    {
        var active = Listing.Import("svc", Details(), ListingStatus.Active, Now);
        var closed = Listing.Import("svc", Details(), ListingStatus.Closed, Now);

        active.TakeDown(Now.AddDays(7)).ShouldBeTrue();
        active.Status.ShouldBe(ListingStatus.Expired);
        active.ModificationTimestamp.ShouldBe(Now.AddDays(7));
        active.TakeDown(Now.AddDays(8)).ShouldBeFalse();      // already off the market
        closed.TakeDown(Now.AddDays(7)).ShouldBeFalse();
        closed.Status.ShouldBe(ListingStatus.Closed);         // history stays history
    }

    [Fact]
    public void ATakenDownListingComesBackWhenTheSourceServesItAgain()
    {
        var l = Listing.Import("svc", Details(), ListingStatus.Active, Now);
        l.TakeDown(Now.AddDays(7));

        l.ApplyImport(Details(), ListingStatus.Active, Now.AddDays(8));

        l.Status.ShouldBe(ListingStatus.Active);
    }

    [Fact]
    public void OnlyTheImporterTakesAnImportedListingDown() =>
        Should.Throw<DomainException>(() => Listing.Create("agent-1", Details(), Now).TakeDown(Now));
}
