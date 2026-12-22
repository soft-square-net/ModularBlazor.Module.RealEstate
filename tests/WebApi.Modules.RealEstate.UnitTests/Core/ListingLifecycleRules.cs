using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.RealEstate.UnitTests.Core;

/// <summary>Holds, expiry and promotion: what the listing allows and what time does to it.</summary>
public class ListingLifecycleRules
{
    private readonly TestClock _clock = new();

    private Listing OnMarket(DateTimeOffset? expires = null)
    {
        var d = ListingRules.Details() with { ExpirationDate = expires };
        var listing = Listing.Create("agent-1", d, _clock.Now);
        listing.ChangeStatus(ListingStatus.Active, null, _clock.Now);
        return listing;
    }

    [Fact]
    public void AHoldKeepsItsEndDateAndItEndsByItselfBackToActive()
    {
        var listing = OnMarket();
        var until = _clock.Now.AddDays(7);
        listing.ChangeStatus(ListingStatus.Hold, null, _clock.Now, until);
        listing.HoldUntil.ShouldBe(until);

        listing.Sweep(_clock.Now.AddDays(6)).Any.ShouldBeFalse();
        listing.Status.ShouldBe(ListingStatus.Hold);

        var change = listing.Sweep(_clock.Now.AddDays(7));
        change.Released.ShouldBeTrue();
        listing.Status.ShouldBe(ListingStatus.Active);
        listing.HoldUntil.ShouldBeNull();
    }

    [Fact]
    public void AHoldWithoutADateIsNeverReleasedByTime()
    {
        var listing = OnMarket();
        listing.ChangeStatus(ListingStatus.Hold, null, _clock.Now);

        listing.Sweep(_clock.Now.AddDays(400)).Any.ShouldBeFalse();
        listing.Status.ShouldBe(ListingStatus.Hold);
    }

    [Theory]
    [InlineData(-1)] // in the past
    [InlineData(0)]
    [InlineData(91)] // over the limit
    public void AHoldEndsWithinNinetyDaysFromNow(int days)
    {
        var listing = OnMarket();
        Should.Throw<DomainException>(() => listing.ChangeStatus(ListingStatus.Hold, null, _clock.Now, _clock.Now.AddDays(days)));
    }

    [Fact]
    public void OnlyAHoldHasAnEndDate()
    {
        var listing = OnMarket();
        Should.Throw<DomainException>(() => listing.ChangeStatus(ListingStatus.Pending, null, _clock.Now, _clock.Now.AddDays(3)));
    }

    [Fact]
    public void ALeavingTheHoldForAnotherStatusForgetsItsEndDate()
    {
        var listing = OnMarket();
        listing.ChangeStatus(ListingStatus.Hold, null, _clock.Now, _clock.Now.AddDays(3));
        listing.ChangeStatus(ListingStatus.Active, null, _clock.Now);

        listing.HoldUntil.ShouldBeNull();
    }

    [Fact]
    public void AnActiveListingExpiresWhenItsDateComesAndCannotBePutBackBeforeTheDateIsChanged()
    {
        var listing = OnMarket(_clock.Now.AddDays(30));

        listing.Sweep(_clock.Now.AddDays(29)).Any.ShouldBeFalse();
        listing.Sweep(_clock.Now.AddDays(30)).Expired.ShouldBeTrue();
        listing.Status.ShouldBe(ListingStatus.Expired);

        _clock.Advance(TimeSpan.FromDays(31));
        Should.Throw<DomainException>(() => listing.ChangeStatus(ListingStatus.Active, null, _clock.Now)).Message.ShouldContain("expiration date");

        listing.Edit(ListingRules.Details() with { ExpirationDate = _clock.Now.AddDays(30) }, "agent-1", _clock.Now);
        listing.ChangeStatus(ListingStatus.Active, null, _clock.Now);
        listing.Status.ShouldBe(ListingStatus.Active);
    }

    [Fact]
    public void AHoldThatEndsAfterTheExpirationDateReleasesAndExpiresInOneSweep()
    {
        var listing = OnMarket(_clock.Now.AddDays(10));
        listing.ChangeStatus(ListingStatus.Hold, null, _clock.Now, _clock.Now.AddDays(5));

        var change = listing.Sweep(_clock.Now.AddDays(12));

        change.Released.ShouldBeTrue();
        change.Expired.ShouldBeTrue();
        listing.Status.ShouldBe(ListingStatus.Expired);
    }

    [Fact]
    public void APromotedListingIsFeaturedUntilItsDateThenNotAndIsLabelledSponsoredOnlyWhenPaid()
    {
        var listing = OnMarket();
        listing.Feature(_clock.Now.AddDays(10), sponsored: true, _clock.Now);
        listing.IsFeatured.ShouldBeTrue();
        listing.IsSponsored.ShouldBeTrue();

        listing.Sweep(_clock.Now.AddDays(9)).Any.ShouldBeFalse();
        listing.Sweep(_clock.Now.AddDays(10)).Unfeatured.ShouldBeTrue();
        listing.IsFeatured.ShouldBeFalse();
        listing.IsSponsored.ShouldBeFalse();
        listing.FeaturedUntil.ShouldBeNull();
    }

    [Theory]
    [InlineData(ListingStatus.Draft)]
    [InlineData(ListingStatus.Hold)]
    [InlineData(ListingStatus.Closed)]
    public void OnlyAListingOnTheMarketCanBeFeatured(ListingStatus status)
    {
        var listing = Listing.Create("agent-1", ListingRules.Details(), _clock.Now);
        if (status != ListingStatus.Draft)
        {
            listing.ChangeStatus(ListingStatus.Active, null, _clock.Now);
            listing.ChangeStatus(status, status == ListingStatus.Closed ? 1m : null, _clock.Now);
        }

        Should.Throw<DomainException>(() => listing.Feature(_clock.Now.AddDays(5), false, _clock.Now));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-2)]
    [InlineData(366)]
    public void APromotionEndsWithinAYearFromNow(int days) =>
        Should.Throw<DomainException>(() => OnMarket().Feature(_clock.Now.AddDays(days), false, _clock.Now));

    [Fact]
    public void LeavingTheMarketEndsThePromotion()
    {
        var listing = OnMarket();
        listing.Feature(_clock.Now.AddDays(10), true, _clock.Now);

        listing.ChangeStatus(ListingStatus.Withdrawn, null, _clock.Now);

        listing.IsFeatured.ShouldBeFalse();
        listing.IsSponsored.ShouldBeFalse();
    }

    [Fact]
    public void ExpiringEndsThePromotionToo()
    {
        var listing = OnMarket(_clock.Now.AddDays(5));
        listing.Feature(_clock.Now.AddDays(100), false, _clock.Now);

        listing.Sweep(_clock.Now.AddDays(6)).Expired.ShouldBeTrue();

        listing.IsFeatured.ShouldBeFalse();
    }

    [Fact]
    public void ASweepWithNothingDueDoesNotTouchTheListing()
    {
        var listing = OnMarket();
        var version = listing.Version;

        listing.Sweep(_clock.Now.AddDays(1)).Any.ShouldBeFalse();

        listing.Version.ShouldBe(version);
    }

    [Fact]
    public void TheDueSpecPicksOnlyWhatTimeHasSomethingToDoWith()
    {
        var now = _clock.Now.AddDays(20);
        var held = OnMarket(); held.ChangeStatus(ListingStatus.Hold, null, _clock.Now, _clock.Now.AddDays(5));
        var heldLong = OnMarket(); heldLong.ChangeStatus(ListingStatus.Hold, null, _clock.Now, _clock.Now.AddDays(30));
        var expiring = OnMarket(_clock.Now.AddDays(10));
        var fresh = OnMarket(_clock.Now.AddDays(100));
        var promoted = OnMarket(); promoted.Feature(_clock.Now.AddDays(15), false, _clock.Now);
        var promotedLong = OnMarket(); promotedLong.Feature(_clock.Now.AddDays(60), false, _clock.Now);
        var all = new[] { held, heldLong, expiring, fresh, promoted, promotedLong };

        var due = new DueListingsSpec(now, 100).Evaluate(all).ToList();

        due.ShouldBe([held, expiring, promoted], ignoreOrder: true);
    }
}
