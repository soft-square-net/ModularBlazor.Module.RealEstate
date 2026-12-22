using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;

namespace soft.square.net.WebApi.Modules.RealEstate.UnitTests.Core;

/// <summary>The listing's rules: its details, price history and lifecycle, with no database.</summary>
public class ListingRules
{
    private readonly TestClock _clock = new();

    internal static ListingDetails Details(decimal? price = 2_500_000m, string currency = "EGP", string? country = "EG", string? city = "القاهرة") =>
        new("شقة للبيع في التجمع", ListingPurpose.ForSale, "Residential", "Apartment", price, currency, BedroomsTotal: 3, BathroomsTotalInteger: 2,
            LivingArea: 180m, Country: country, City: city, Latitude: 30.0131m, Longitude: 31.4381m);

    private Listing NewListing(ListingDetails? details = null) => Listing.Create("agent-1", details ?? Details(), _clock.Now);

    [Fact]
    public void ANewListingIsADraftWithItsFirstPriceInTheHistory()
    {
        var listing = NewListing();

        listing.Status.ShouldBe(ListingStatus.Draft);
        listing.ListingKey.ShouldNotBe(Guid.Empty);
        listing.OriginalListPrice.ShouldBe(2_500_000m);
        listing.PriceHistory.Count.ShouldBe(1);
        listing.PriceHistory[0].OldPrice.ShouldBeNull();
        listing.PriceHistory[0].NewPrice.ShouldBe(2_500_000m);
        listing.Title.ShouldBe("شقة للبيع في التجمع");
    }

    [Fact]
    public void AChangedPriceIsRecordedAndAnUnchangedOneIsNot()
    {
        var listing = NewListing();
        _clock.Advance(TimeSpan.FromDays(1));

        listing.Edit(Details(price: 2_500_000m), "agent-2", _clock.Now);
        listing.PriceHistory.Count.ShouldBe(1);

        listing.Edit(Details(price: 2_300_000m), "agent-2", _clock.Now);
        listing.PriceHistory.Count.ShouldBe(2);
        listing.PriceHistory[1].OldPrice.ShouldBe(2_500_000m);
        listing.PriceHistory[1].NewPrice.ShouldBe(2_300_000m);
        listing.PriceHistory[1].ChangedBy.ShouldBe("agent-2");
        listing.OriginalListPrice.ShouldBe(2_500_000m);
        listing.Version.ShouldBe(2);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void ATitleIsRequired(string title) =>
        Should.Throw<DomainException>(() => NewListing(Details() with { Title = title }));

    [Theory]
    [InlineData("egp1")]
    [InlineData("جنيه")]
    [InlineData("")]
    public void TheCurrencyIsAThreeLetterCode(string currency) =>
        Should.Throw<DomainException>(() => NewListing(Details(currency: currency)));

    [Fact]
    public void TheCurrencyAndCountryAreUpperCased()
    {
        var listing = NewListing(Details(currency: "sar", country: "sa"));

        listing.Currency.ShouldBe("SAR");
        listing.Country.ShouldBe("SA");
    }

    [Fact]
    public void LatitudeAndLongitudeComeTogetherAndInRange()
    {
        Should.Throw<DomainException>(() => NewListing(Details() with { Longitude = null }));
        Should.Throw<DomainException>(() => NewListing(Details() with { Latitude = 91m }));
        Should.Throw<DomainException>(() => NewListing(Details() with { Longitude = -181m }));
    }

    [Fact]
    public void NumbersMustMakeSense()
    {
        Should.Throw<DomainException>(() => NewListing(Details(price: -1m)));
        Should.Throw<DomainException>(() => NewListing(Details() with { LivingArea = 0m }));
        Should.Throw<DomainException>(() => NewListing(Details() with { BedroomsTotal = -1 }));
        Should.Throw<DomainException>(() => NewListing(Details() with { YearBuilt = 20 }));
    }

    [Fact]
    public void ADraftNeedsAPriceACountryAndACityToGoPublic()
    {
        var incomplete = NewListing(Details(price: null, country: null, city: null));

        var error = Should.Throw<DomainException>(() => incomplete.ChangeStatus(ListingStatus.Active, null, _clock.Now));

        error.Message.ShouldContain("price");
        error.Message.ShouldContain("country");
        error.Message.ShouldContain("city");
        incomplete.Status.ShouldBe(ListingStatus.Draft);
    }

    [Fact]
    public void ActivatingSetsTheOnMarketDateOnce()
    {
        var listing = NewListing();
        listing.ChangeStatus(ListingStatus.Active, null, _clock.Now);
        var first = listing.OnMarketDate;
        _clock.Advance(TimeSpan.FromDays(3));
        listing.ChangeStatus(ListingStatus.Hold, null, _clock.Now);
        listing.ChangeStatus(ListingStatus.Active, null, _clock.Now);

        first.ShouldBe(TestClock.Start);
        listing.OnMarketDate.ShouldBe(first);
    }

    [Fact]
    public void ClosingNeedsTheClosePriceAndIsFinal()
    {
        var listing = NewListing();
        listing.ChangeStatus(ListingStatus.Active, null, _clock.Now);

        Should.Throw<DomainException>(() => listing.ChangeStatus(ListingStatus.Closed, null, _clock.Now));
        listing.ChangeStatus(ListingStatus.Closed, 2_400_000m, _clock.Now);

        listing.ClosePrice.ShouldBe(2_400_000m);
        Should.Throw<DomainException>(() => listing.ChangeStatus(ListingStatus.Active, null, _clock.Now));
        Should.Throw<DomainException>(() => listing.Edit(Details(), "agent-1", _clock.Now));
    }

    [Theory]
    [InlineData(ListingStatus.Draft, ListingStatus.Closed)]
    [InlineData(ListingStatus.Draft, ListingStatus.Pending)]
    [InlineData(ListingStatus.Expired, ListingStatus.Closed)]
    [InlineData(ListingStatus.Canceled, ListingStatus.Active)]
    public void TheLifecycleRefusesAMoveItDoesNotAllow(ListingStatus from, ListingStatus to) =>
        ListingStatuses.Next(from).ShouldNotContain(to);

    [Fact]
    public void OnlyADraftCanBeDeleted()
    {
        var listing = NewListing();
        listing.EnsureDeletable();

        listing.ChangeStatus(ListingStatus.Active, null, _clock.Now);
        Should.Throw<DomainException>(listing.EnsureDeletable);
    }

    [Fact]
    public void TheModulesOwnStatusesAreNotStandardStatuses()
    {
        ListingStatuses.ToStandardStatus(ListingStatus.Draft).ShouldBeNull();
        ListingStatuses.ToStandardStatus(ListingStatus.InReview).ShouldBeNull();
        ListingStatuses.ToStandardStatus(ListingStatus.ActiveUnderContract).ShouldBe("Active Under Contract");
        ListingStatuses.ToStandardStatus(ListingStatus.ComingSoon).ShouldBe("Coming Soon");
        ListingStatuses.ToStandardStatus(ListingStatus.Closed).ShouldBe("Closed");
    }

    [Fact]
    public void EveryStatusAfterTheFirstTwoIsAStandardStatus()
    {
        foreach (var status in Enum.GetValues<ListingStatus>().Where(s => s > ListingStatus.InReview))
            ListingStatuses.ToStandardStatus(status).ShouldNotBeNull();
    }
}
