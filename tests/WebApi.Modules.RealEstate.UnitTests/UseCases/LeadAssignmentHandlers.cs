using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.UseCases;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Leads;
using Ardalis.Specification;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;

namespace soft.square.net.WebApi.Modules.RealEstate.UnitTests.UseCases;

/// <summary>Handing a lead to a user (phase A1): the lead's own rules, the assign and take use cases, and the inbox filter.</summary>
public sealed class LeadAssignmentHandlers
{
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 9, 0, 0, TimeSpan.Zero);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly IRepository<Lead> _leads = Substitute.For<IRepository<Lead>>();
    private readonly IAccessScopes _access = Substitute.For<IAccessScopes>();
    private readonly IUserNames _names = Substitute.For<IUserNames>();
    private readonly IIntegrationEvents _events = Substitute.For<IIntegrationEvents>();
    private readonly TestClock _clock = new();

    public LeadAssignmentHandlers()
    {
        _access.UserId.Returns("boss-1");
        _access.HasPermissionAsync(Arg.Any<string>(), Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>()).Returns(true);
        _names.ResolveAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<IReadOnlyCollection<string>>().Where(id => id.StartsWith("user-")).Select(id => new UserDisplayName(id, "Name of " + id)).ToList());
    }

    private static Lead NewLead(string? sourceName = null) =>
        Lead.Create(7, "agent-9", new LeadInput("Mona", "01001234567", null, "hi", "I agree", "en"), Now, 24, sourceName);

    private Lead Found(Lead lead)
    {
        _leads.FirstOrDefaultAsync(Arg.Any<ISpecification<Lead>>(), Arg.Any<CancellationToken>()).Returns(lead);
        return lead;
    }

    private AssignLeadHandler Assign => new(_leads, _access, _names, _events, _clock, new LeadMail(Substitute.For<IReadRepository<Listing>>(), Options.Create(new RealEstateOptions { Notify = new NotifyOptions { Leads = LeadMailMode.Off } }), _events));
    private TakeLeadHandler Take => new(_leads, _access, _events, _clock);

    [Fact]
    public void AssigningRemembersWhoWhenAndBumpsTheVersionOnceAndTheSameUserChangesNothing()
    {
        var lead = NewLead();

        lead.Assign("user-1", "boss-1", Now).ShouldBeTrue();
        lead.AssignedUserId.ShouldBe("user-1");
        (lead.AssignedBy, lead.AssignedAt, lead.Version).ShouldBe(("boss-1", Now, 1));

        lead.Assign("user-1", "boss-2", Now.AddHours(1)).ShouldBeFalse();
        (lead.AssignedBy, lead.Version).ShouldBe(("boss-1", 1));

        lead.Assign(null, "boss-1", Now.AddHours(2)).ShouldBeTrue();
        lead.AssignedUserId.ShouldBeNull();
        lead.Version.ShouldBe(2);
    }

    [Fact]
    public void ALeadPassedOnToAnAgencyCannotBeAssignedAndIdsAreBounded()
    {
        Should.Throw<DomainException>(() => NewLead("agency:cairo").Assign("user-1", "boss-1", Now)).Message.ShouldContain("passed on");
        Should.Throw<DomainException>(() => NewLead().Assign(new string('x', Lead.UserIdLength + 1), "boss-1", Now));
        Should.Throw<DomainException>(() => NewLead().Assign("user-1", " ", Now));
    }

    [Fact]
    public async Task AnAssignmentIsSavedWithAnEventThatCarriesIdsOnly()
    {
        var lead = Found(NewLead());

        var result = await Assign.Handle(new AssignLeadCommand(1, 0, "user-1"), Ct);

        result.IsSuccess.ShouldBeTrue();
        result.Value.AssignedUserId.ShouldBe("user-1");
        _events.Received(1).Publish(RealEstateEvents.LeadAssigned, Arg.Is<LeadAssigned>(e => e.AssignedUserId == "user-1" && e.PreviousUserId == null && e.ListingId == 7), Arg.Any<string>());
        await _leads.Received(1).UpdateAsync(lead, Ct);
    }

    [Fact]
    public async Task AnAssigneeWhoIsNotAMemberIsRefusedAndAnUnavailableDirectoryIsSaid()
    {
        Found(NewLead());

        var stranger = await Assign.Handle(new AssignLeadCommand(1, 0, "someone-else"), Ct);
        stranger.Status.ShouldBe(ResultStatus.Invalid);

        _names.ResolveAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>()).Returns<IReadOnlyList<UserDisplayName>>(_ => throw new UserNamesUnavailableException("down"));
        var down = await Assign.Handle(new AssignLeadCommand(1, 0, "user-1"), Ct);
        down.Status.ShouldBe(ResultStatus.Unavailable);
        _events.DidNotReceiveWithAnyArgs().Publish(default!, default(LeadAssigned)!, default!);
    }

    [Fact]
    public async Task ATakeBackNeedsNoDirectoryAndAStaleVersionOrAMissingLeadIsSaid()
    {
        var lead = Found(NewLead());
        lead.Assign("user-1", "boss-1", Now);

        var back = await Assign.Handle(new AssignLeadCommand(1, 1, null), Ct);
        back.IsSuccess.ShouldBeTrue();
        back.Value.AssignedUserId.ShouldBeNull();
        await _names.DidNotReceiveWithAnyArgs().ResolveAsync(default!, default);

        (await Assign.Handle(new AssignLeadCommand(1, 0, "user-1"), Ct)).Status.ShouldBe(ResultStatus.Conflict);
        _leads.FirstOrDefaultAsync(Arg.Any<ISpecification<Lead>>(), Arg.Any<CancellationToken>()).Returns((Lead?)null);
        (await Assign.Handle(new AssignLeadCommand(9, 0, "user-1"), Ct)).Status.ShouldBe(ResultStatus.NotFound);
    }

    [Fact]
    public async Task ALeadPassedOnToAnAgencyAnswersAsInvalid()
    {
        Found(NewLead("agency:cairo"));

        (await Assign.Handle(new AssignLeadCommand(1, 0, "user-1"), Ct)).Status.ShouldBe(ResultStatus.Invalid);
    }

    [Fact]
    public async Task TakingAnUnassignedLeadAssignsItToTheCallerButNeverStealsOne()
    {
        var lead = Found(NewLead());

        var taken = await Take.Handle(new TakeLeadCommand(1, 0), Ct);
        taken.IsSuccess.ShouldBeTrue();
        taken.Value.AssignedUserId.ShouldBe("boss-1");
        _events.Received(1).Publish(RealEstateEvents.LeadAssigned, Arg.Is<LeadAssigned>(e => e.AssignedUserId == "boss-1"), Arg.Any<string>());

        // Again by the same person: nothing changes, no second event.
        (await Take.Handle(new TakeLeadCommand(1, 1), Ct)).IsSuccess.ShouldBeTrue();
        _events.ReceivedWithAnyArgs(1).Publish(default!, default(LeadAssigned)!, default!);

        // Somebody else has it: not taken.
        lead.Assign("user-2", "boss-2", Now);
        (await Take.Handle(new TakeLeadCommand(1, lead.Version), Ct)).Status.ShouldBe(ResultStatus.Conflict);
    }

    [Fact]
    public void TheInboxFilterTurnsMeIntoTheCallersIdAndKeepsNoneAndIds()
    {
        LeadAssignment.ResolveFilter(null, _access, out var all).IsSuccess.ShouldBeTrue();
        all.ShouldBeNull();
        LeadAssignment.ResolveFilter("ME", _access, out var mine).IsSuccess.ShouldBeTrue();
        mine.ShouldBe("boss-1");
        LeadAssignment.ResolveFilter("none", _access, out var none).IsSuccess.ShouldBeTrue();
        none.ShouldBe(LeadFilter.None);
        LeadAssignment.ResolveFilter(" user-3 ", _access, out var one).IsSuccess.ShouldBeTrue();
        one.ShouldBe("user-3");
        LeadAssignment.ResolveFilter(new string('x', 200), _access, out _).Status.ShouldBe(ResultStatus.Invalid);

        _access.UserId.Returns((string?)null);
        LeadAssignment.ResolveFilter("me", _access, out _).Status.ShouldBe(ResultStatus.Forbidden);
    }
}
