using Ardalis.Specification;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.UnitTests.Core;
using soft.square.net.WebApi.Modules.RealEstate.UseCases;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Leads;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings.SetUnit;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Units;

namespace soft.square.net.WebApi.Modules.RealEstate.UnitTests.UseCases;

/// <summary>Who sees which lead (phase A2): a grant for the tenant or a unit, or the lead is the caller's own; the unit follows the listing.</summary>
public sealed class LeadVisibilityRules
{
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 9, 0, 0, TimeSpan.Zero);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly Guid Branch = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Team = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly string BranchPath = "/" + UnitPathRules.Id(Branch);
    private static readonly string TeamPath = BranchPath + "/" + UnitPathRules.Id(Team);
    private static readonly string OtherPath = "/" + UnitPathRules.Id(Guid.Parse("33333333-3333-3333-3333-333333333333"));

    private readonly IAccessScopes _access = Substitute.For<IAccessScopes>();

    private static Lead NewLead(string agent = "agent-9", string? unitPath = null, string? assignedTo = null)
    {
        var lead = Lead.Create(7, agent, new LeadInput("Mona", "01001234567", null, null, "I agree", "en"), Now, 24, unitPath: unitPath);
        if (assignedTo is not null) lead.Assign(assignedTo, "boss", Now);
        return lead;
    }

    /// <summary>The caller is <paramref name="me"/> and holds every permission on exactly these scopes (and nowhere else).</summary>
    private void Holds(string me, params string[] scopes)
    {
        _access.UserId.Returns(me);
        _access.ScopesAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns([.. scopes]);
        _access.HasPermissionAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(scopes.Length > 0);
        _access.HasPermissionAsync(Arg.Any<string>(), Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var asked = call.Arg<IReadOnlyCollection<string>>();
            return scopes.Contains(AccessScope.Tenant) || asked.Any(s => scopes.Contains(s, StringComparer.OrdinalIgnoreCase));
        });
    }

    [Fact]
    public void ALeadKeepsTheUnitOfItsListingWithoutBumpingTheVersionAndFollowsMoves()
    {
        var lead = NewLead(unitPath: TeamPath);
        lead.Scopes.ShouldBe([$"unit:{UnitPathRules.Id(Branch)}", $"unit:{UnitPathRules.Id(Team)}"]);

        lead.SetUnitPath(OtherPath).ShouldBeTrue();
        lead.SetUnitPath(OtherPath).ShouldBeFalse();
        lead.SetUnitPath(null).ShouldBeTrue();
        lead.Scopes.ShouldBeEmpty();

        lead.SetUnitPath(TeamPath);
        var newBranch = "/" + UnitPathRules.Id(Guid.NewGuid()) + BranchPath;
        lead.RebaseUnit(BranchPath, newBranch).ShouldBeTrue();
        lead.UnitPath.ShouldBe(newBranch + "/" + UnitPathRules.Id(Team));
        lead.RebaseUnit("/nothing", "/else").ShouldBeFalse();
        lead.Version.ShouldBe(0);
    }

    [Fact]
    public void ALeadIsItsOwnersWhenAssignedToThemOrWhenNobodyHasItAndItIsAboutTheirListing()
    {
        NewLead(assignedTo: "user-1").IsOwnedBy("user-1").ShouldBeTrue();
        NewLead(assignedTo: "user-1").IsOwnedBy("agent-9").ShouldBeFalse(); // the listing's agent loses it once somebody else has it
        NewLead().IsOwnedBy("agent-9").ShouldBeTrue();
        NewLead().IsOwnedBy("user-1").ShouldBeFalse();
        NewLead().IsOwnedBy("").ShouldBeFalse();
    }

    [Fact]
    public async Task AnOwnerWorksOnTheirLeadWithoutAnyGrantAndNobodyElseDoes()
    {
        Holds("user-1"); // no grant anywhere
        (await LeadAccess.MayWorkAsync(_access, NewLead(assignedTo: "user-1"), Ct)).ShouldBeTrue();
        (await LeadAccess.MayWorkAsync(_access, NewLead(agent: "user-1"), Ct)).ShouldBeTrue();
        (await LeadAccess.MayWorkAsync(_access, NewLead(agent: "user-1", assignedTo: "user-2"), Ct)).ShouldBeFalse();
        (await LeadAccess.MayWorkAsync(_access, NewLead(), Ct)).ShouldBeFalse();
        (await LeadAccess.MayAsync(_access, RealEstatePermissions.Leads, NewLead(assignedTo: "user-1"), Ct)).ShouldBeFalse(); // ownership is no grant: no erasing, no assigning
    }

    [Fact]
    public async Task AGrantOnAUnitCoversItsLeadsAndTheOnesBelowAndATenantGrantCoversAll()
    {
        Holds("clerk", $"unit:{UnitPathRules.Id(Branch)}");
        (await LeadAccess.MayWorkAsync(_access, NewLead(unitPath: BranchPath), Ct)).ShouldBeTrue();
        (await LeadAccess.MayWorkAsync(_access, NewLead(unitPath: TeamPath), Ct)).ShouldBeTrue();
        (await LeadAccess.MayWorkAsync(_access, NewLead(unitPath: OtherPath), Ct)).ShouldBeFalse();
        (await LeadAccess.MayWorkAsync(_access, NewLead(), Ct)).ShouldBeFalse(); // a lead of a listing with no unit is the tenant's

        Holds("head", AccessScope.Tenant);
        (await LeadAccess.MayWorkAsync(_access, NewLead(unitPath: OtherPath), Ct)).ShouldBeTrue();
        (await LeadAccess.MayWorkAsync(_access, NewLead(), Ct)).ShouldBeTrue();
    }

    [Fact]
    public async Task TheInboxShowsEverythingToATenantGrantAndTheUnitsAndOwnLeadsOtherwise()
    {
        Holds("head", AccessScope.Tenant);
        (await LeadAccess.VisibilityAsync(_access, Ct)).ShouldBeNull();

        Holds("clerk", $"unit:{UnitPathRules.Id(Branch)}", "unit:not-an-id");
        var visibility = await LeadAccess.VisibilityAsync(_access, Ct);
        visibility!.Me.ShouldBe("clerk");
        visibility.UnitIds.ShouldContain(UnitPathRules.Id(Branch));

        var leads = new[]
        {
            NewLead(unitPath: TeamPath),                              // clerk's branch
            NewLead(unitPath: OtherPath),                             // another branch
            NewLead(agent: "clerk", unitPath: OtherPath),             // clerk's own listing
            NewLead(unitPath: OtherPath, assignedTo: "clerk"),        // handed to clerk
            NewLead(agent: "clerk", unitPath: OtherPath, assignedTo: "user-2"), // clerk's listing, but somebody else has it
            NewLead(),                                                // no unit
        };
        new LeadsPageSpec(new LeadFilter(), 1, 20, visibility).Evaluate(leads).ShouldBe([leads[0], leads[2], leads[3]], ignoreOrder: true);
        new LeadsPageSpec(new LeadFilter(), 1, 20, LeadAccess.OwnOnly(_access)).Evaluate(leads).ShouldBe([leads[2], leads[3]], ignoreOrder: true);
    }

    [Fact]
    public async Task ALeadTheCallerMayNotSeeIsNotFoundAndOnesTheyMayNotChangeAreForbidden()
    {
        var leads = Substitute.For<IRepository<Lead>>();
        var reader = Substitute.For<IReadRepository<Lead>>();
        var lead = NewLead(unitPath: OtherPath);
        leads.FirstOrDefaultAsync(Arg.Any<ISpecification<Lead>>(), Arg.Any<CancellationToken>()).Returns(lead);
        reader.FirstOrDefaultAsync(Arg.Any<ISpecification<Lead>>(), Arg.Any<CancellationToken>()).Returns(lead);
        Holds("clerk", $"unit:{UnitPathRules.Id(Branch)}");

        (await new GetLeadHandler(reader, _access).Handle(new GetLeadQuery(1), Ct)).Status.ShouldBe(ResultStatus.NotFound);
        (await new FollowLeadHandler(leads, new TestClock(), _access).Handle(new FollowLeadCommand(1, 0, LeadStatus.Contacted, null), Ct)).Status.ShouldBe(ResultStatus.NotFound);
        (await new DeleteLeadHandler(leads, _access).Handle(new DeleteLeadCommand(1, 0), Ct)).Status.ShouldBe(ResultStatus.Forbidden);
        (await new RetryLeadForwardHandler(leads, new TestClock(), _access).Handle(new RetryLeadForwardCommand(1, 0), Ct)).Status.ShouldBe(ResultStatus.Forbidden);
        var assign = new AssignLeadHandler(leads, _access, Substitute.For<IUserNames>(), Substitute.For<IIntegrationEvents>(), new TestClock(), new LeadMail(Substitute.For<IReadRepository<Listing>>(), Options.Create(new RealEstateOptions()), Substitute.For<IIntegrationEvents>()));
        (await assign.Handle(new AssignLeadCommand(1, 0, null), Ct)).Status.ShouldBe(ResultStatus.Forbidden);

        Holds("clerk", $"unit:{UnitPathRules.Id(Branch)}");
        var inBranch = NewLead(unitPath: TeamPath);
        reader.FirstOrDefaultAsync(Arg.Any<ISpecification<Lead>>(), Arg.Any<CancellationToken>()).Returns(inBranch);
        (await new GetLeadHandler(reader, _access).Handle(new GetLeadQuery(1), Ct)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task TheMyLeadsListNeedsASignedInUserAndNoGrant()
    {
        var reader = Substitute.For<IReadRepository<Lead>>();
        Holds("user-1");
        reader.ListAsync(Arg.Any<ISpecification<Lead>>(), Arg.Any<CancellationToken>()).Returns(new List<Lead> { NewLead(assignedTo: "user-1") });
        reader.CountAsync(Arg.Any<ISpecification<Lead>>(), Arg.Any<CancellationToken>()).Returns(1);
        var handler = new ListMyLeadsHandler(reader, Options.Create(new RealEstateOptions()), _access);

        var mine = await handler.Handle(new ListMyLeadsQuery(new LeadFilter(Assigned: "someone-else")), Ct);
        mine.IsSuccess.ShouldBeTrue();
        mine.Value.Items.Count.ShouldBe(1);

        _access.UserId.Returns((string?)null);
        (await handler.Handle(new ListMyLeadsQuery(new LeadFilter()), Ct)).Status.ShouldBe(ResultStatus.Forbidden);
    }

    [Fact]
    public async Task GivingAListingAUnitMovesItsLeadsWithIt()
    {
        var listings = Substitute.For<IRepository<Listing>>();
        var leads = Substitute.For<IRepository<Lead>>();
        var listing = Listing.Create("agent-9", ListingRules.Details(), Now);
        var lead = NewLead();
        listings.FirstOrDefaultAsync(Arg.Any<ISpecification<Listing>>(), Arg.Any<CancellationToken>()).Returns(listing);
        leads.ListAsync(Arg.Any<ISpecification<Lead>>(), Arg.Any<CancellationToken>()).Returns(new List<Lead> { lead });
        Holds("agent-9", AccessScope.Tenant);

        var result = await new SetListingUnitHandler(listings, leads, _access, Substitute.For<IIntegrationEvents>(), new TestClock())
            .Handle(new SetListingUnitCommand(1, listing.Version, Team, TeamPath), Ct);

        result.IsSuccess.ShouldBeTrue();
        lead.UnitPath.ShouldBe(TeamPath);
    }

    [Fact]
    public async Task AMovedUnitMovesTheLeadsToo()
    {
        var listings = Substitute.For<IRepository<Listing>>();
        var leads = Substitute.For<IRepository<Lead>>();
        listings.ListAsync(Arg.Any<ISpecification<Listing>>(), Arg.Any<CancellationToken>()).Returns(new List<Listing>());
        var lead = NewLead(unitPath: TeamPath);
        leads.ListAsync(Arg.Any<ISpecification<Lead>>(), Arg.Any<CancellationToken>()).Returns(new List<Lead> { lead });
        var newBranch = "/" + UnitPathRules.Id(Guid.NewGuid()) + BranchPath;
        var data = System.Text.Json.JsonSerializer.SerializeToElement(new { unitId = Branch, oldPath = BranchPath, newPath = newBranch }, System.Text.Json.JsonSerializerOptions.Web);

        await new OrgUnitMovedHandler(listings, leads, NullLogger<OrgUnitMovedHandler>.Instance)
            .HandleAsync(new IntegrationEnvelope(Guid.NewGuid(), OrgUnitMovedHandler.Type, "acme", "unit:x", TestClock.Start, "c", "organization", data), Ct);

        lead.UnitPath.ShouldBe(newBranch + "/" + UnitPathRules.Id(Team));
        lead.Version.ShouldBe(0);
    }
}
