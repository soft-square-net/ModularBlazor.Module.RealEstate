using Ardalis.Specification;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.Core.LocationAggregate;
using soft.square.net.WebApi.Modules.RealEstate.UnitTests.Core;
using soft.square.net.WebApi.Modules.RealEstate.UseCases;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings.ChangeStatus;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings.Create;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings.Delete;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings.Edit;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings.GetById;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings.List;

namespace soft.square.net.WebApi.Modules.RealEstate.UnitTests.UseCases;

/// <summary>The listing use cases over substituted repositories and platform contracts: no database, no host.</summary>
public class ListingHandlers
{
    private readonly IRepository<Listing> _listings = Substitute.For<IRepository<Listing>>();
    private readonly IReadRepository<Listing> _reader = Substitute.For<IReadRepository<Listing>>();
    private readonly IReadRepository<Location> _places = Substitute.For<IReadRepository<Location>>();
    private readonly IAccessScopes _access = Substitute.For<IAccessScopes>();
    private readonly IIntegrationEvents _events = Substitute.For<IIntegrationEvents>();
    private readonly TestClock _clock = new();
    private readonly IOptions<RealEstateOptions> _options = Options.Create(new RealEstateOptions { MaxPageSize = 50 });

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ListingHandlers() => GrantEverywhere(_access);

    /// <summary>A caller who holds every permission tenant-wide: the rights checks pass, as they did before unit scopes.</summary>
    public static void GrantEverywhere(IAccessScopes access)
    {
        access.HasPermissionAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
        access.HasPermissionAsync(Arg.Any<string>(), Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>()).Returns(true);
        access.ScopesAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(new[] { AccessScope.Tenant });
    }

    private Listing Stored(int edits = 0)
    {
        var listing = Listing.Create("agent-1", ListingRules.Details(), _clock.Now);
        for (var i = 0; i < edits; i++) listing.Edit(ListingRules.Details(), "agent-1", _clock.Now);
        _listings.FirstOrDefaultAsync(Arg.Any<ISpecification<Listing>>(), Arg.Any<CancellationToken>()).Returns(listing);
        return listing;
    }

    [Fact]
    public async Task CreateNeedsASignedInCaller()
    {
        var result = await new CreateListingHandler(_listings, _places, _access, _clock).Handle(new CreateListingCommand(ListingRules.Details()), Ct);

        result.Status.ShouldBe(ResultStatus.Unauthorized);
        await _listings.DidNotReceiveWithAnyArgs().AddAsync(default!, Ct);
    }

    [Fact]
    public async Task CreateAddsADraftByTheCaller()
    {
        _access.UserId.Returns("agent-7");
        _listings.AddAsync(Arg.Any<Listing>(), Arg.Any<CancellationToken>()).Returns(call => call.Arg<Listing>());

        var result = await new CreateListingHandler(_listings, _places, _access, _clock).Handle(new CreateListingCommand(ListingRules.Details()), Ct);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ListAgentKey.ShouldBe("agent-7");
        result.Value.Status.ShouldBe(ListingStatus.Draft);
        result.Value.PriceHistory.Count.ShouldBe(1);
        result.Value.NextStatuses.ShouldContain(ListingStatus.InReview);
    }

    [Fact]
    public async Task EditIsNotFoundForAMissingListing()
    {
        _access.UserId.Returns("agent-1");
        _listings.FirstOrDefaultAsync(Arg.Any<ISpecification<Listing>>(), Arg.Any<CancellationToken>()).Returns((Listing?)null);

        var result = await new EditListingHandler(_listings, _places, _access, _events, Substitute.For<soft.square.net.WebApi.Modules.RealEstate.UseCases.Review.IReviewAnnouncer>(), _clock).Handle(new EditListingCommand(9, 0, ListingRules.Details()), Ct);

        result.Status.ShouldBe(ResultStatus.NotFound);
    }

    [Fact]
    public async Task EditWithAStaleVersionIsAConflictAndSavesNothing()
    {
        _access.UserId.Returns("agent-1");
        Stored(edits: 2);

        var result = await new EditListingHandler(_listings, _places, _access, _events, Substitute.For<soft.square.net.WebApi.Modules.RealEstate.UseCases.Review.IReviewAnnouncer>(), _clock).Handle(new EditListingCommand(1, 1, ListingRules.Details()), Ct);

        result.Status.ShouldBe(ResultStatus.Conflict);
        await _listings.DidNotReceiveWithAnyArgs().UpdateAsync(default!, Ct);
    }

    [Fact]
    public async Task EditChangesThePriceAndPublishesTheEvent()
    {
        _access.UserId.Returns("agent-2");
        Stored();

        var result = await new EditListingHandler(_listings, _places, _access, _events, Substitute.For<soft.square.net.WebApi.Modules.RealEstate.UseCases.Review.IReviewAnnouncer>(), _clock)
            .Handle(new EditListingCommand(1, 0, ListingRules.Details(price: 2_000_000m)), Ct);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ListPrice.ShouldBe(2_000_000m);
        result.Value.PriceHistory.Count.ShouldBe(2);
        result.Value.Version.ShouldBe(1);
        _events.Received(1).Publish(RealEstateEvents.ListingChanged, Arg.Any<ListingChanged>(), "listing:0");
        await _listings.Received(1).UpdateAsync(Arg.Any<Listing>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PublishingNeedsThePublishRoute()
    {
        Stored();

        var result = await new ChangeListingStatusHandler(_listings, _access, _events, Microsoft.Extensions.Options.Options.Create(new RealEstateOptions()), _clock)
            .Handle(new ChangeListingStatusCommand(1, 0, ListingStatus.Active, null, MayPublish: false), Ct);

        result.Status.ShouldBe(ResultStatus.Forbidden);
        await _listings.DidNotReceiveWithAnyArgs().UpdateAsync(default!, Ct);
    }

    [Fact]
    public async Task APublishRouteActivatesAndPublishesTheEvent()
    {
        Stored();

        var result = await new ChangeListingStatusHandler(_listings, _access, _events, Microsoft.Extensions.Options.Options.Create(new RealEstateOptions()), _clock)
            .Handle(new ChangeListingStatusCommand(1, 0, ListingStatus.Active, null, MayPublish: true), Ct);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Status.ShouldBe(ListingStatus.Active);
        result.Value.OnMarketDate.ShouldBe(TestClock.Start);
        _events.Received(1).Publish(RealEstateEvents.ListingStatusChanged, Arg.Is<ListingStatusChanged>(e => e.From == "Draft" && e.To == "Active"), "listing:0");
    }

    [Fact]
    public async Task AWithdrawalNeedsNoPublishPermission()
    {
        var listing = Stored();
        listing.ChangeStatus(ListingStatus.Active, null, _clock.Now);

        var result = await new ChangeListingStatusHandler(_listings, _access, _events, Microsoft.Extensions.Options.Options.Create(new RealEstateOptions()), _clock)
            .Handle(new ChangeListingStatusCommand(1, 1, ListingStatus.Withdrawn, null, MayPublish: false), Ct);

        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task ListRefusesABadPageAndAnInvertedPriceRange()
    {
        var handler = new ListListingsHandler(_reader, _access, _options);

        (await handler.Handle(new ListListingsQuery(new ListingFilter(), 0), Ct)).Status.ShouldBe(ResultStatus.Invalid);
        (await handler.Handle(new ListListingsQuery(new ListingFilter(), 1, 51), Ct)).Status.ShouldBe(ResultStatus.Invalid);
        (await handler.Handle(new ListListingsQuery(new ListingFilter(MinPrice: 5, MaxPrice: 1)), Ct)).Status.ShouldBe(ResultStatus.Invalid);
        (await handler.Handle(new ListListingsQuery(new ListingFilter(Text: "a")), Ct)).Status.ShouldBe(ResultStatus.Invalid);
    }

    [Fact]
    public async Task ListNormalizesArabicDigitsInTheText()
    {
        _reader.ListAsync(Arg.Any<ISpecification<Listing>>(), Arg.Any<CancellationToken>()).Returns([]);
        _reader.CountAsync(Arg.Any<ISpecification<Listing>>(), Arg.Any<CancellationToken>()).Returns(0);

        var result = await new ListListingsHandler(_reader, _access, _options).Handle(new ListListingsQuery(new ListingFilter(Text: "شقة ٣")), Ct);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Total.ShouldBe(0);
    }

    [Fact]
    public async Task GetByIdIsNotFoundForAMissingListing()
    {
        _reader.FirstOrDefaultAsync(Arg.Any<ISpecification<Listing>>(), Arg.Any<CancellationToken>()).Returns((Listing?)null);

        (await new GetListingByIdHandler(_reader, _access).Handle(new GetListingByIdQuery(5), Ct)).Status.ShouldBe(ResultStatus.NotFound);
    }

    [Fact]
    public async Task DeleteRefusesAListingThatIsNotADraft()
    {
        var listing = Stored();
        listing.ChangeStatus(ListingStatus.Active, null, _clock.Now);

        await Should.ThrowAsync<DomainException>(() => new DeleteListingHandler(_listings, _access).Handle(new DeleteListingCommand(1, 1), Ct).AsTask());
        await _listings.DidNotReceiveWithAnyArgs().DeleteAsync(default!, Ct);
    }

    [Fact]
    public async Task DeleteRemovesADraft()
    {
        Stored();

        (await new DeleteListingHandler(_listings, _access).Handle(new DeleteListingCommand(1, 0), Ct)).Status.ShouldBe(ResultStatus.NoContent);
        await _listings.Received(1).DeleteAsync(Arg.Any<Listing>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateRefusesAnUnknownLocation()
    {
        _access.UserId.Returns("agent-1");
        _places.AnyAsync(Arg.Any<ISpecification<Location>>(), Arg.Any<CancellationToken>()).Returns(false);

        var result = await new CreateListingHandler(_listings, _places, _access, _clock)
            .Handle(new CreateListingCommand(ListingRules.Details() with { LocationId = 99 }), Ct);

        result.Status.ShouldBe(ResultStatus.Invalid);
        await _listings.DidNotReceiveWithAnyArgs().AddAsync(default!, Ct);
    }

    [Fact]
    public async Task CreateKeepsAKnownLocation()
    {
        _access.UserId.Returns("agent-1");
        _places.AnyAsync(Arg.Any<ISpecification<Location>>(), Arg.Any<CancellationToken>()).Returns(true);
        _listings.AddAsync(Arg.Any<Listing>(), Arg.Any<CancellationToken>()).Returns(call => call.Arg<Listing>());

        var result = await new CreateListingHandler(_listings, _places, _access, _clock)
            .Handle(new CreateListingCommand(ListingRules.Details() with { LocationId = 4 }), Ct);

        result.IsSuccess.ShouldBeTrue();
        result.Value.LocationId.ShouldBe(4);
    }
}
