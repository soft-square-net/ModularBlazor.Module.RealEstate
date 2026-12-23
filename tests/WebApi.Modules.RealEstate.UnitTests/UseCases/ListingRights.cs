using Ardalis.Specification;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.UnitTests.Core;
using soft.square.net.WebApi.Modules.RealEstate.UseCases;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings.Edit;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings.GetById;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings.List;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings.SetUnit;

namespace soft.square.net.WebApi.Modules.RealEstate.UnitTests.UseCases;

/// <summary>Rights per listing: a tenant-wide grant, a grant on a unit (and below it), and the agent's own listings.</summary>
public class ListingRights
{
    private static readonly Guid Branch = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Team = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly string BranchPath = "/" + UnitPathRules.Id(Branch);
    private static readonly string TeamPath = BranchPath + "/" + UnitPathRules.Id(Team);

    private readonly IRepository<Listing> _listings = Substitute.For<IRepository<Listing>>();
    private readonly IReadRepository<Listing> _reader = Substitute.For<IReadRepository<Listing>>();
    private readonly IAccessScopes _access = Substitute.For<IAccessScopes>();
    private readonly IIntegrationEvents _events = Substitute.For<IIntegrationEvents>();
    private readonly TestClock _clock = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A listing of "agent-1" in the Team unit (below Branch), found by every spec.</summary>
    private Listing InTeam()
    {
        var listing = Listing.Create("agent-1", ListingRules.Details(), _clock.Now);
        listing.SetUnit(Team, TeamPath, _clock.Now);
        _listings.FirstOrDefaultAsync(Arg.Any<ISpecification<Listing>>(), Arg.Any<CancellationToken>()).Returns(listing);
        _reader.FirstOrDefaultAsync(Arg.Any<ISpecification<Listing>>(), Arg.Any<CancellationToken>()).Returns(listing);
        return listing;
    }

    /// <summary>The caller holds the permission only on the given scopes (a real check: it passes when the listing carries one of them).</summary>
    private void Holds(string user, params string[] grantedScopes)
    {
        _access.UserId.Returns(user);
        _access.HasPermissionAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(grantedScopes.Length > 0);
        _access.HasPermissionAsync(Arg.Any<string>(), Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<IReadOnlyCollection<string>>().Any(s => grantedScopes.Contains(s) || grantedScopes.Contains(AccessScope.Tenant)));
        _access.ScopesAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(grantedScopes);
    }

    private EditListingHandler Edit() => new(_listings, Substitute.For<IReadRepository<soft.square.net.WebApi.Modules.RealEstate.Core.LocationAggregate.Location>>(), _access, _events, Substitute.For<soft.square.net.WebApi.Modules.RealEstate.UseCases.Review.IReviewAnnouncer>(), _clock);

    [Fact]
    public void ThePathScopesTheUnitAndItsAncestors()
    {
        InTeam().Scopes.ShouldBe([$"unit:{UnitPathRules.Id(Branch)}", $"unit:{UnitPathRules.Id(Team)}"]);
    }

    [Fact]
    public void AUnitNeedsAWellFormedPathEndingWithItsId()
    {
        var listing = Listing.Create("agent-1", ListingRules.Details(), _clock.Now);
        Should.Throw<DomainException>(() => listing.SetUnit(Team, BranchPath, _clock.Now));
        Should.Throw<DomainException>(() => listing.SetUnit(Team, "nope", _clock.Now));
        Should.Throw<DomainException>(() => listing.SetUnit(null, TeamPath, _clock.Now));
        listing.SetUnit(null, null, _clock.Now);
        listing.Scopes.ShouldBeEmpty();
    }

    [Fact]
    public async Task AGrantOnTheParentUnitCoversAListingOfTheTeamBelowIt()
    {
        var listing = InTeam();
        Holds("manager", $"unit:{UnitPathRules.Id(Branch)}");

        var result = await Edit().Handle(new EditListingCommand(1, listing.Version, ListingRules.Details()), Ct);

        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task AGrantOnAnotherUnitDoesNotCoverIt()
    {
        var listing = InTeam();
        Holds("manager", $"unit:{UnitPathRules.Id(Guid.NewGuid())}");

        var result = await Edit().Handle(new EditListingCommand(1, listing.Version, ListingRules.Details()), Ct);

        result.Status.ShouldBe(ResultStatus.Forbidden);
        await _listings.DidNotReceiveWithAnyArgs().UpdateAsync(default!, Ct);
    }

    [Fact]
    public async Task AnAgentEditsTheirOwnListingWhateverTheUnit()
    {
        var listing = InTeam();
        Holds("agent-1", $"unit:{UnitPathRules.Id(Guid.NewGuid())}");

        (await Edit().Handle(new EditListingCommand(1, listing.Version, ListingRules.Details()), Ct)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task AnotherAgentCannotEditItWithoutTheUnit()
    {
        var listing = InTeam();
        Holds("agent-2", $"unit:{UnitPathRules.Id(Guid.NewGuid())}");

        (await Edit().Handle(new EditListingCommand(1, listing.Version, ListingRules.Details()), Ct)).Status.ShouldBe(ResultStatus.Forbidden);
    }

    [Fact]
    public async Task AListingTheCallerMayNotReadIsNotFound()
    {
        InTeam();
        Holds("agent-2", $"unit:{UnitPathRules.Id(Guid.NewGuid())}");

        (await new GetListingByIdHandler(_reader, _access).Handle(new GetListingByIdQuery(1), Ct)).Status.ShouldBe(ResultStatus.NotFound);
    }

    [Fact]
    public async Task TheStaffListIsNotNarrowedForATenantWideGrantAndNarrowedOtherwise()
    {
        _reader.ListAsync(Arg.Any<ISpecification<Listing>>(), Arg.Any<CancellationToken>()).Returns([]);
        _reader.CountAsync(Arg.Any<ISpecification<Listing>>(), Arg.Any<CancellationToken>()).Returns(0);
        var handler = new ListListingsHandler(_reader, _access, Options.Create(new RealEstateOptions { MaxPageSize = 50 }));

        Holds("boss", AccessScope.Tenant);
        (await ListingAccess.VisibilityAsync(_access, RealEstatePermissions.Read, Ct)).ShouldBeNull();

        Holds("manager", $"unit:{UnitPathRules.Id(Branch).ToUpperInvariant()}", "category:x");
        var narrowed = await ListingAccess.VisibilityAsync(_access, RealEstatePermissions.Read, Ct);
        narrowed.ShouldNotBeNull();
        narrowed.Me.ShouldBe("manager");
        narrowed.UnitIds.ShouldBe([UnitPathRules.Id(Branch)]);
        (await handler.Handle(new ListListingsQuery(new ListingFilter()), Ct)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void TheVisibilityFilterKeepsOwnListingsAndTheGrantedUnitsListings()
    {
        var mine = Listing.Create("manager", ListingRules.Details(), _clock.Now);
        var inBranch = Listing.Create("agent-1", ListingRules.Details(), _clock.Now);
        inBranch.SetUnit(Team, TeamPath, _clock.Now);
        var elsewhere = Listing.Create("agent-1", ListingRules.Details(), _clock.Now);
        var other = Guid.NewGuid();
        elsewhere.SetUnit(other, "/" + UnitPathRules.Id(other), _clock.Now);

        var spec = new ListingsPageSpec(new ListingFilter(), 1, 50, new ListingVisibility("manager", [UnitPathRules.Id(Branch)]));

        spec.Evaluate([mine, inBranch, elsewhere]).ShouldBe([mine, inBranch], ignoreOrder: true);
    }

    [Fact]
    public async Task GivingAListingToAUnitNeedsARightOnThatUnit()
    {
        var listing = Listing.Create("agent-1", ListingRules.Details(), _clock.Now);
        _listings.FirstOrDefaultAsync(Arg.Any<ISpecification<Listing>>(), Arg.Any<CancellationToken>()).Returns(listing);
        var leads = Substitute.For<IRepository<Lead>>();
        leads.ListAsync(Arg.Any<ISpecification<Lead>>(), Arg.Any<CancellationToken>()).Returns(new List<Lead>());
        var handler = new SetListingUnitHandler(_listings, leads, _access, _events, _clock);

        // Holds the right on the listing (it is theirs) but not on the unit.
        Holds("agent-1", $"unit:{UnitPathRules.Id(Guid.NewGuid())}");
        (await handler.Handle(new SetListingUnitCommand(1, listing.Version, Team, TeamPath), Ct)).Status.ShouldBe(ResultStatus.Forbidden);

        Holds("agent-1", $"unit:{UnitPathRules.Id(Branch)}");
        var ok = await handler.Handle(new SetListingUnitCommand(1, listing.Version, Team, TeamPath), Ct);
        ok.IsSuccess.ShouldBeTrue();
        ok.Value.UnitId.ShouldBe(Team);
        ok.Value.UnitPath.ShouldBe(TeamPath);
    }
}
