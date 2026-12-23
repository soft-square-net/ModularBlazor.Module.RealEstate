using Ardalis.Specification;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.Core.LocationAggregate;
using soft.square.net.WebApi.Modules.RealEstate.UnitTests.Core;
using soft.square.net.WebApi.Modules.RealEstate.UseCases;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings.ChangeStatus;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings.Edit;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Review;

namespace soft.square.net.WebApi.Modules.RealEstate.UnitTests.UseCases;

/// <summary>What the use cases do about the review: submit, withdraw, edit while a run waits, and the required-review switch.</summary>
public class ReviewHandlers
{
    private static readonly Guid Unit = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly string Path = "/" + UnitPathRules.Id(Guid.Parse("11111111-1111-1111-1111-111111111111")) + "/" + UnitPathRules.Id(Unit);

    private readonly IRepository<Listing> _listings = Substitute.For<IRepository<Listing>>();
    private readonly IReadRepository<Location> _places = Substitute.For<IReadRepository<Location>>();
    private readonly IAccessScopes _access = Substitute.For<IAccessScopes>();
    private readonly IIntegrationEvents _events = Substitute.For<IIntegrationEvents>();
    private readonly IReviewAnnouncer _announcer = Substitute.For<IReviewAnnouncer>();
    private readonly TestClock _clock = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ReviewHandlers() => ListingHandlers.GrantEverywhere(_access);

    private Listing Stored(bool submitted = false, bool live = false)
    {
        var listing = Listing.Create("agent-1", ListingRules.Details(), _clock.Now);
        listing.SetUnit(Unit, Path, _clock.Now);
        if (submitted || live) listing.SubmitForReview(_clock.Now);
        if (live) listing.AttachReviewRun("run-1");
        _listings.FirstOrDefaultAsync(Arg.Any<ISingleResultSpecification<Listing>>(), Arg.Any<CancellationToken>()).Returns(listing);
        _access.UserId.Returns("agent-1");
        return listing;
    }

    [Fact]
    public async Task SubmittingMovesTheDraftToReviewAndTellsTheWorkflow()
    {
        var listing = Stored();

        var result = await new SubmitListingForReviewHandler(_listings, _access, _announcer, _events, _clock).Handle(new SubmitListingForReviewCommand(1, listing.Version), Ct);

        result.IsSuccess.ShouldBeTrue();
        listing.Status.ShouldBe(ListingStatus.InReview);
        _announcer.Received(1).Announce(listing, ReviewWorkflow.Submitted);
        await _listings.Received(1).UpdateAsync(listing, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SubmittingNeedsTheListingsUnit()
    {
        var listing = Listing.Create("agent-1", ListingRules.Details(), _clock.Now);
        _listings.FirstOrDefaultAsync(Arg.Any<ISingleResultSpecification<Listing>>(), Arg.Any<CancellationToken>()).Returns(listing);

        await Should.ThrowAsync<DomainException>(async () =>
            await new SubmitListingForReviewHandler(_listings, _access, _announcer, _events, _clock).Handle(new SubmitListingForReviewCommand(1, listing.Version), Ct));
        _announcer.DidNotReceiveWithAnyArgs().Announce(default!, default!);
    }

    [Fact]
    public async Task ASubmissionOfAStaleVersionIsAConflict()
    {
        var listing = Stored();

        var result = await new SubmitListingForReviewHandler(_listings, _access, _announcer, _events, _clock).Handle(new SubmitListingForReviewCommand(1, listing.Version + 1), Ct);

        result.Status.ShouldBe(ResultStatus.Conflict);
        _announcer.DidNotReceiveWithAnyArgs().Announce(default!, default!);
    }

    [Fact]
    public async Task WithdrawingAListingWithARunTellsTheWorkflow()
    {
        var listing = Stored(live: true);

        var result = await new WithdrawListingFromReviewHandler(_listings, _access, _announcer, _events, _clock).Handle(new WithdrawListingFromReviewCommand(1, listing.Version), Ct);

        result.IsSuccess.ShouldBeTrue();
        listing.Status.ShouldBe(ListingStatus.Draft);
        _announcer.Received(1).Announce(listing, ReviewWorkflow.Withdrawn);
    }

    [Fact]
    public async Task WithdrawingAListingWithoutARunTellsNobody()
    {
        var listing = Stored(submitted: true);

        var result = await new WithdrawListingFromReviewHandler(_listings, _access, _announcer, _events, _clock).Handle(new WithdrawListingFromReviewCommand(1, listing.Version), Ct);

        result.IsSuccess.ShouldBeTrue();
        _announcer.DidNotReceiveWithAnyArgs().Announce(default!, default!);
    }

    [Fact]
    public async Task EditingWhileARunWaitsRestartsTheWait()
    {
        var listing = Stored(live: true);

        var result = await new EditListingHandler(_listings, _places, _access, _events, _announcer, _clock).Handle(new EditListingCommand(1, listing.Version, ListingRules.Details(price: 2_000_000m)), Ct);

        result.IsSuccess.ShouldBeTrue();
        _announcer.Received(1).Announce(listing, ReviewWorkflow.Resubmitted);
    }

    [Fact]
    public async Task EditingAnOrdinaryDraftTellsNobody()
    {
        var listing = Stored();

        await new EditListingHandler(_listings, _places, _access, _events, _announcer, _clock).Handle(new EditListingCommand(1, listing.Version, ListingRules.Details(price: 2_000_000m)), Ct);

        _announcer.DidNotReceiveWithAnyArgs().Announce(default!, default!);
    }

    [Theory]
    [InlineData(ListingStatus.Active)]
    [InlineData(ListingStatus.ComingSoon)]
    [InlineData(ListingStatus.InReview)]
    public async Task WithReviewRequiredADraftDoesNotGoPublicOrToReviewByHand(ListingStatus to)
    {
        var listing = Stored();

        var result = await Change(new RealEstateOptions { ReviewRequired = true }).Handle(new ChangeListingStatusCommand(1, listing.Version, to, null, MayPublish: true), Ct);

        result.Status.ShouldBe(ResultStatus.Conflict);
        listing.Status.ShouldBe(ListingStatus.Draft);
    }

    [Fact]
    public async Task WithoutReviewRequiredADraftGoesPublicByHandAsBefore()
    {
        var listing = Stored();

        var result = await Change(new RealEstateOptions()).Handle(new ChangeListingStatusCommand(1, listing.Version, ListingStatus.Active, null, MayPublish: true), Ct);

        result.IsSuccess.ShouldBeTrue();
        listing.Status.ShouldBe(ListingStatus.Active);
    }

    [Fact]
    public async Task WithReviewRequiredAnActiveListingStillGoesToHold()
    {
        var listing = Stored();
        listing.ChangeStatus(ListingStatus.Active, null, _clock.Now);

        var result = await Change(new RealEstateOptions { ReviewRequired = true }).Handle(new ChangeListingStatusCommand(1, listing.Version, ListingStatus.Hold, null, MayPublish: false, HoldUntil: _clock.Now.AddDays(3)), Ct);

        result.IsSuccess.ShouldBeTrue();
    }

    private ChangeListingStatusHandler Change(RealEstateOptions options) => new(_listings, _access, _events, Options.Create(options), _clock);
}
