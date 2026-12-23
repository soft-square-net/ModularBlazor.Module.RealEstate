using Ardalis.Specification;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Mail;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.UnitTests.Core;
using soft.square.net.WebApi.Modules.RealEstate.UseCases;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Leads;

namespace soft.square.net.WebApi.Modules.RealEstate.UnitTests.UseCases;

/// <summary>Email notices to agents (phase N1): who is told when a lead is handed to them, what the text may hold, and when nothing is sent.</summary>
public sealed class LeadMailNotices
{
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 9, 0, 0, TimeSpan.Zero);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly IReadRepository<Listing> _listings = Substitute.For<IReadRepository<Listing>>();
    private readonly IIntegrationEvents _events = Substitute.For<IIntegrationEvents>();
    private MailRequest? _sent;

    public LeadMailNotices()
    {
        var listing = Listing.Create("agent-9", ListingRules.Details() with { Title = "Villa in Sheikh Zayed" }, Now);
        _listings.FirstOrDefaultAsync(Arg.Any<ISpecification<Listing>>(), Arg.Any<CancellationToken>()).Returns(listing);
        _events.Publish(MailEvents.Requested, Arg.Do<MailRequest>(r => _sent = r), Arg.Any<string>()).Returns(default(IntegrationEnvelope)!);
    }

    private LeadMail Mail(LeadMailMode mode = LeadMailMode.Assigned, string? baseUrl = null) =>
        new(_listings, Options.Create(new RealEstateOptions { Notify = new NotifyOptions { Leads = mode, AppBaseUrl = baseUrl } }), _events);

    private static Lead Assigned(string? to = "user-1")
    {
        var lead = Lead.Create(7, "agent-9", new LeadInput("Mona Visitor", "01001234567", "mona@example.com", "Is parking included?", "I agree", "en"), Now, 24);
        if (to is not null) lead.Assign(to, "boss-1", Now);
        return lead;
    }

    [Fact]
    public async Task TheAssigneeIsToldInBothLanguagesWithTheListingButNothingOfTheVisitor()
    {
        await Mail().LeadAssignedAsync(Assigned(), "boss-1", Ct);

        _sent.ShouldNotBeNull();
        _sent.UserIds.ShouldBe(["user-1"]);
        _sent.Kind.ShouldBe(LeadMail.AssignedKind);
        _sent.Essential.ShouldBeFalse(); // members can turn it off
        _sent.RequestedBy.ShouldBe("boss-1");
        _sent.Problem().ShouldBeNull();
        _sent.Content.Keys.ShouldBe(["en", "ar"], ignoreOrder: true);
        var everything = string.Join(" ", _sent.Content.Values.SelectMany(c => c.Paragraphs.Append(c.Subject)));
        everything.ShouldContain("Villa in Sheikh Zayed");
        foreach (var secret in new[] { "Mona", "01001234567", "mona@example.com", "parking" }) everything.ShouldNotContain(secret);
    }

    [Fact]
    public async Task NothingIsSentWhenMailIsOffTheLeadIsUnassignedOrSelfAssigned()
    {
        await Mail(LeadMailMode.Off).LeadAssignedAsync(Assigned(), "boss-1", Ct);
        await Mail().LeadAssignedAsync(Assigned(to: null), "boss-1", Ct);
        await Mail().LeadAssignedAsync(Assigned("boss-1"), "boss-1", Ct);

        _sent.ShouldBeNull();
    }

    [Fact]
    public async Task TheButtonNeedsAnAbsoluteHttpAddressAndOpensMyLeads()
    {
        await Mail(baseUrl: "https://crm.example.com/").LeadAssignedAsync(Assigned(), "boss-1", Ct);
        _sent!.Content["en"].ButtonUrl.ShouldBe("https://crm.example.com/realestate/my-leads");
        _sent.Content["ar"].ButtonText.ShouldNotBeNullOrWhiteSpace();
        _sent.Problem().ShouldBeNull();

        foreach (var bad in new[] { "crm.example.com", "ftp://crm.example.com", "", "   ", null })
        {
            _sent = null;
            await Mail(baseUrl: bad).LeadAssignedAsync(Assigned(), "boss-1", Ct);
            _sent.ShouldNotBeNull();
            _sent.Content["en"].ButtonUrl.ShouldBeNull();
            _sent.Problem().ShouldBeNull();
        }
    }

    private static Listing OnMarket(string agent = "agent-9") =>
        Listing.Import(agent, ListingRules.Details() with { Title = "Villa in Sheikh Zayed" }, ListingStatus.Active, Now, null, null);

    private static Lead Incoming(string? source = null, string? assignedTo = null)
    {
        var lead = Lead.Create(7, "agent-9", new LeadInput("Mona Visitor", "01001234567", "mona@example.com", "Is parking included?", "I agree", "en"), Now, 24, source);
        if (assignedTo is not null && source is null) lead.Assign(assignedTo, "boss-1", Now);
        return lead;
    }

    [Fact]
    public void ANewLeadTellsTheListingsAgentOnlyWhenNewLeadMailIsOnAndHoldsNoVisitorData()
    {
        Mail(LeadMailMode.Assigned).LeadReceived(Incoming(), OnMarket());
        Mail(LeadMailMode.Off).LeadReceived(Incoming(), OnMarket());
        _sent.ShouldBeNull();

        Mail(LeadMailMode.AssignedAndNew, "https://crm.example.com").LeadReceived(Incoming(), OnMarket("agent-9"));

        _sent.ShouldNotBeNull();
        _sent.UserIds.ShouldBe(["agent-9"]);
        _sent.Kind.ShouldBe(LeadMail.NewKind);
        _sent.Essential.ShouldBeFalse();
        _sent.Problem().ShouldBeNull();
        _sent.Content["en"].ButtonUrl.ShouldBe("https://crm.example.com/realestate/my-leads");
        var everything = string.Join(" ", _sent.Content.Values.SelectMany(c => c.Paragraphs.Append(c.Subject)));
        everything.ShouldContain("Villa in Sheikh Zayed");
        foreach (var secret in new[] { "Mona", "01001234567", "mona@example.com", "parking" }) everything.ShouldNotContain(secret);
    }

    [Fact]
    public void ALeadPassedOnToAnAgencySendsNoNewLeadMail()
    {
        Mail(LeadMailMode.AssignedAndNew).LeadReceived(Incoming(source: "agency:nile"), OnMarket());

        _sent.ShouldBeNull();
    }

    [Fact]
    public async Task AListingThatCannotBeReadIsNamedByItsNumberAndAssigningStillWorks()
    {
        _listings.FirstOrDefaultAsync(Arg.Any<ISpecification<Listing>>(), Arg.Any<CancellationToken>()).Returns((Listing?)null);

        await Mail(LeadMailMode.AssignedAndNew).LeadAssignedAsync(Assigned(), "boss-1", Ct);

        _sent!.Content["en"].Paragraphs[0].ShouldContain("#7");
    }
}
