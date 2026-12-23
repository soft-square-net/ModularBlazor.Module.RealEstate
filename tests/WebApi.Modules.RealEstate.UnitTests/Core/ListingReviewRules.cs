using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;

namespace soft.square.net.WebApi.Modules.RealEstate.UnitTests.Core;

/// <summary>The review's rules on the listing itself: submit, the stored run, the decisions, and the lock while a run is live.</summary>
public class ListingReviewRules
{
    private readonly TestClock _clock = new();
    private static readonly Guid Unit = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly string Path = "/" + UnitPathRules.Id(Guid.Parse("11111111-1111-1111-1111-111111111111")) + "/" + UnitPathRules.Id(Unit);

    private Listing Draft(bool inUnit = true, ListingDetails? details = null)
    {
        var listing = Listing.Create("agent-1", details ?? ListingRules.Details(), _clock.Now);
        if (inUnit) listing.SetUnit(Unit, Path, _clock.Now);
        return listing;
    }

    private Listing Live()
    {
        var listing = Draft();
        listing.SubmitForReview(_clock.Now);
        listing.AttachReviewRun("run-1");
        return listing;
    }

    [Fact]
    public void ADraftInAUnitIsSubmittedAndWaitsWithoutARun()
    {
        var listing = Draft();

        listing.SubmitForReview(_clock.Now);

        listing.Status.ShouldBe(ListingStatus.InReview);
        listing.ReviewRunId.ShouldBeNull();
        listing.ReviewLive.ShouldBeFalse();
    }

    [Fact]
    public void AListingWithoutAUnitCannotBeSubmitted() =>
        Should.Throw<DomainException>(() => Draft(inUnit: false).SubmitForReview(_clock.Now));

    [Fact]
    public void AnIncompleteListingCannotBeSubmitted() =>
        Should.Throw<DomainException>(() => Draft(details: ListingRules.Details(price: null)).SubmitForReview(_clock.Now));

    [Fact]
    public void OnlyADraftIsSubmitted()
    {
        var listing = Live();

        Should.Throw<DomainException>(() => listing.SubmitForReview(_clock.Now));
    }

    [Fact]
    public void ASubmissionForgetsTheRunOfAnEarlierReview()
    {
        var listing = Live();
        listing.WithdrawFromReview(_clock.Now);

        listing.SubmitForReview(_clock.Now);

        listing.ReviewRunId.ShouldBeNull();
    }

    [Fact]
    public void ARunIsStoredOnlyForAListingInReview()
    {
        var listing = Draft();

        Should.Throw<DomainException>(() => listing.AttachReviewRun("run-1"));
    }

    [Fact]
    public void WhileARunIsLiveOnlyTheReviewMovesTheListing()
    {
        var listing = Live();

        listing.ReviewLive.ShouldBeTrue();
        Should.Throw<DomainException>(() => listing.ChangeStatus(ListingStatus.Active, null, _clock.Now));
        Should.Throw<DomainException>(() => listing.ChangeStatus(ListingStatus.Draft, null, _clock.Now));
    }

    [Fact]
    public void WithoutARunTheManualRulesStillApply()
    {
        var listing = Draft();
        listing.SubmitForReview(_clock.Now);

        listing.ChangeStatus(ListingStatus.Active, null, _clock.Now);

        listing.Status.ShouldBe(ListingStatus.Active);
    }

    [Theory]
    [InlineData(ListingStatus.Active)]
    [InlineData(ListingStatus.ComingSoon)]
    [InlineData(ListingStatus.Draft)]
    [InlineData(ListingStatus.Canceled)]
    public void ADecisionMovesTheListingAndRecordsWhoWhenAndWhy(ListingStatus to)
    {
        var listing = Live();

        listing.Decide(to, "reviewer-1", "  تمت المراجعة  ", _clock.Now);

        listing.Status.ShouldBe(to);
        listing.ReviewedBy.ShouldBe("reviewer-1");
        listing.ReviewNote.ShouldBe("تمت المراجعة");
        listing.ReviewedAt.ShouldBe(_clock.Now);
        listing.ReviewLive.ShouldBeFalse();
    }

    [Theory]
    [InlineData(ListingStatus.Pending)]
    [InlineData(ListingStatus.Closed)]
    [InlineData(ListingStatus.InReview)]
    public void AReviewMovesToTheFourDecisionsOnly(ListingStatus to) =>
        Should.Throw<DomainException>(() => Live().Decide(to, "reviewer-1", null, _clock.Now));

    [Fact]
    public void ANoteIsAtMost500Characters() =>
        Should.Throw<DomainException>(() => Live().Decide(ListingStatus.Draft, "reviewer-1", new string('x', 501), _clock.Now));

    [Fact]
    public void ApprovingAnIncompleteListingIsRefused()
    {
        var listing = Draft(details: ListingRules.Details(price: null));
        listing.ChangeStatus(ListingStatus.InReview, null, _clock.Now);
        listing.AttachReviewRun("run-1");

        Should.Throw<DomainException>(() => listing.Decide(ListingStatus.Active, "reviewer-1", null, _clock.Now));
    }

    [Fact]
    public void WithdrawingReturnsTheListingToDraftAndKeepsTheRunUntilANewSubmission()
    {
        var listing = Live();

        listing.WithdrawFromReview(_clock.Now);

        listing.Status.ShouldBe(ListingStatus.Draft);
        listing.ReviewRunId.ShouldBe("run-1");
        listing.ReviewLive.ShouldBeFalse();
    }

    [Fact]
    public void AListingUnderReviewStaysInItsUnit()
    {
        var listing = Live();

        Should.Throw<DomainException>(() => listing.SetUnit(null, null, _clock.Now));
    }
}
