using System.Text.Json;
using Ardalis.Specification;
using Microsoft.Extensions.Logging.Abstractions;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.UnitTests.Core;
using soft.square.net.WebApi.Modules.RealEstate.UseCases;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Units;

namespace soft.square.net.WebApi.Modules.RealEstate.UnitTests.UseCases;

/// <summary>Listings follow a moved Organization unit: their stored paths are rebased, the version stays.</summary>
public class OrgUnitMoved
{
    private static readonly Guid Branch = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Team = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid NewParent = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly string OldBranch = "/" + UnitPathRules.Id(Branch);
    private static readonly string NewBranch = "/" + UnitPathRules.Id(NewParent) + OldBranch;

    private readonly IRepository<Listing> _listings = Substitute.For<IRepository<Listing>>();
    private readonly IRepository<Lead> _leads = Substitute.For<IRepository<Lead>>();
    private readonly TestClock _clock = new();

    public OrgUnitMoved() => _leads.ListAsync(Arg.Any<ISpecification<Lead>>(), Arg.Any<CancellationToken>()).Returns(new List<Lead>());

    private Listing In(Guid unit, string path)
    {
        var listing = Listing.Create("agent-1", ListingRules.Details(), _clock.Now);
        listing.SetUnit(unit, path, _clock.Now);
        return listing;
    }

    private static IntegrationEnvelope Moved(string oldPath, string newPath) =>
        new(Guid.NewGuid(), OrgUnitMovedHandler.Type, "acme", "unit:x", TestClock.Start, "c", "organization",
            JsonSerializer.SerializeToElement(new { unitId = Branch, orgId = Guid.NewGuid(), newParentId = NewParent, oldPath, newPath, version = 2 }, JsonSerializerOptions.Web));

    [Fact]
    public void TheEventIsAHandledSubscription() =>
        RealEstateEvents.Subscriptions.ShouldContain(OrgUnitMovedHandler.Type);

    [Fact]
    public async Task ListingsAtAndBelowTheMovedUnitAreRebasedWithoutANewVersion()
    {
        var atBranch = In(Branch, OldBranch);
        var inTeam = In(Team, OldBranch + "/" + UnitPathRules.Id(Team));
        var version = inTeam.Version;
        _listings.ListAsync(Arg.Any<ISpecification<Listing>>(), Arg.Any<CancellationToken>()).Returns([atBranch, inTeam]);

        await new OrgUnitMovedHandler(_listings, _leads, NullLogger<OrgUnitMovedHandler>.Instance)
            .HandleAsync(Moved(OldBranch, NewBranch), TestContext.Current.CancellationToken);

        atBranch.UnitPath.ShouldBe(NewBranch);
        inTeam.UnitPath.ShouldBe(NewBranch + "/" + UnitPathRules.Id(Team));
        inTeam.Scopes.ShouldBe([$"unit:{UnitPathRules.Id(NewParent)}", $"unit:{UnitPathRules.Id(Branch)}", $"unit:{UnitPathRules.Id(Team)}"]);
        inTeam.Version.ShouldBe(version);
        await _listings.DidNotReceiveWithAnyArgs().UpdateAsync(default!, default); // the inbox transaction saves
    }

    [Fact]
    public async Task ANeighbourWithTheSamePrefixIsLeftAlone()
    {
        var sibling = Guid.Parse("11111111-1111-1111-1111-111111111112");
        var other = In(sibling, "/" + UnitPathRules.Id(sibling));
        _listings.ListAsync(Arg.Any<ISpecification<Listing>>(), Arg.Any<CancellationToken>()).Returns([other]);

        await new OrgUnitMovedHandler(_listings, _leads, NullLogger<OrgUnitMovedHandler>.Instance)
            .HandleAsync(Moved(OldBranch, NewBranch), TestContext.Current.CancellationToken);

        other.UnitPath.ShouldBe("/" + UnitPathRules.Id(sibling));
    }

    [Fact]
    public async Task ANoOpMoveDoesNotEvenLoadListings()
    {
        await new OrgUnitMovedHandler(_listings, _leads, NullLogger<OrgUnitMovedHandler>.Instance)
            .HandleAsync(Moved(OldBranch, OldBranch), TestContext.Current.CancellationToken);

        await _listings.DidNotReceiveWithAnyArgs().ListAsync(Arg.Any<ISpecification<Listing>>(), default);
    }

    [Fact]
    public void TheSpecMatchesTheUnitAndWhatIsBelowIt()
    {
        var inside = In(Team, OldBranch + "/" + UnitPathRules.Id(Team));
        var self = In(Branch, OldBranch);
        var sibling = Guid.Parse("11111111-1111-1111-1111-111111111112");
        var outside = In(sibling, "/" + UnitPathRules.Id(sibling));
        var none = Listing.Create("agent-1", ListingRules.Details(), _clock.Now);

        new ListingsInUnitTreeSpec(OldBranch).Evaluate([inside, self, outside, none]).ShouldBe([inside, self], ignoreOrder: true);
    }
}
