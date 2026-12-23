using Ardalis.Specification;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.UnitTests.Core;
using soft.square.net.WebApi.Modules.RealEstate.UseCases;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Leads;

namespace soft.square.net.WebApi.Modules.RealEstate.UnitTests.UseCases;

/// <summary>The enquiry use cases over substituted repositories: the public form's guards, the inbox, retention and the CSV.</summary>
public class LeadHandlers
{
    private readonly IRepository<Lead> _leads = Substitute.For<IRepository<Lead>>();
    private readonly IReadRepository<Lead> _leadReader = Substitute.For<IReadRepository<Lead>>();
    private readonly IReadRepository<Listing> _listings = Substitute.For<IReadRepository<Listing>>();
    private readonly IIntegrationEvents _events = Substitute.For<IIntegrationEvents>();
    private readonly TestClock _clock = new();
    private readonly RealEstateOptions _settings = new() { LeadsPerHour = 3, LeadRetentionMonths = 12 };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A caller who holds every permission for every lead (these tests are about the use cases, not the rights).</summary>
    private static IAccessScopes Allowed()
    {
        var access = Substitute.For<IAccessScopes>();
        access.HasPermissionAsync(Arg.Any<string>(), Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>()).Returns(true);
        return access;
    }

    private SubmitLeadHandler Submit() => new(_leads, _listings, LeadFormAndJob.NoAgencies(), _events, Options.Create(_settings), _clock, new LeadMail(_listings, Options.Create(_settings), _events));

    private Listing OnMarket()
    {
        var listing = Listing.Create("agent-9", ListingRules.Details(), _clock.Now);
        _listings.FirstOrDefaultAsync(Arg.Any<ISpecification<Listing>>(), Arg.Any<CancellationToken>()).Returns(listing);
        return listing;
    }

    private static SubmitLeadCommand Enquiry(bool consent = true, string? website = null) =>
        new(Guid.NewGuid(), "Mona", "01001234567", null, "Is it free?", "ar-EG", consent, website);

    [Fact]
    public async Task AnEnquiryStoresALeadWithTheServersConsentTextAndPublishesAnEventWithoutPersonalData()
    {
        OnMarket();
        _leads.CountAsync(Arg.Any<ISpecification<Lead>>(), Arg.Any<CancellationToken>()).Returns(0);
        Lead? stored = null;
        _leads.AddAsync(Arg.Do<Lead>(l => stored = l), Arg.Any<CancellationToken>()).Returns(c => c.Arg<Lead>());

        var result = await Submit().Handle(Enquiry(), Ct);

        result.IsSuccess.ShouldBeTrue();
        stored.ShouldNotBeNull();
        stored.AgentKey.ShouldBe("agent-9");
        stored.Language.ShouldBe("ar");
        stored.ConsentText.ShouldBe(LeadConsent.For("ar", 12));
        stored.ExpiresAt.ShouldBe(_clock.Now.AddMonths(12));
        _events.Received(1).Publish(RealEstateEvents.LeadReceived, Arg.Is<LeadReceived>(e => e.AgentKey == "agent-9"), Arg.Any<string>());
        await _leads.Received(1).SaveChangesAsync(Ct);
    }

    [Fact]
    public async Task WithoutConsentNothingIsStored()
    {
        var result = await Submit().Handle(Enquiry(consent: false), Ct);

        result.Status.ShouldBe(ResultStatus.Invalid);
        await _leads.DidNotReceiveWithAnyArgs().AddAsync(default!, Ct);
    }

    [Fact]
    public async Task ABotThatFillsTheHoneypotLooksLikeItWorkedAndStoresNothing()
    {
        var result = await Submit().Handle(Enquiry(website: "http://spam.example"), Ct);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Received.ShouldBeTrue();
        await _leads.DidNotReceiveWithAnyArgs().AddAsync(default!, Ct);
        _events.DidNotReceiveWithAnyArgs().Publish(default!, default!, default!);
    }

    [Fact]
    public async Task AListingThatIsNotOnTheMarketIsNotFound()
    {
        _listings.FirstOrDefaultAsync(Arg.Any<ISpecification<Listing>>(), Arg.Any<CancellationToken>()).Returns((Listing?)null);

        (await Submit().Handle(Enquiry(), Ct)).Status.ShouldBe(ResultStatus.NotFound);
    }

    [Fact]
    public async Task TooManyEnquiriesInAnHourAreTurnedAway()
    {
        OnMarket();
        _leads.CountAsync(Arg.Any<ISpecification<Lead>>(), Arg.Any<CancellationToken>()).Returns(3);

        (await Submit().Handle(Enquiry(), Ct)).Status.ShouldBe(ResultStatus.Unavailable);
        await _leads.DidNotReceiveWithAnyArgs().AddAsync(default!, Ct);
    }

    [Fact]
    public async Task TheConsentTextFollowsTheLanguageAndSaysTheRetention()
    {
        var handler = new GetLeadConsentHandler(Options.Create(new RealEstateOptions { LeadRetentionMonths = 18, PrivacyUrl = "/privacy" }), _listings, LeadFormAndJob.NoAgencies());

        var en = (await handler.Handle(new GetLeadConsentQuery("en-US"), Ct)).Value;
        var ar = (await handler.Handle(new GetLeadConsentQuery("ar"), Ct)).Value;

        en.Text.ShouldContain("18 months");
        en.PrivacyUrl.ShouldBe("/privacy");
        ar.Language.ShouldBe("ar");
        ar.Text.ShouldContain("18");
    }

    [Fact]
    public async Task FollowingUpAtAStaleVersionConflictsAndAtTheRightOneSaves()
    {
        var lead = Lead.Create(1, "agent-1", new LeadInput("Mona", "01001234567", null, null, "ok", "ar"), _clock.Now, 12);
        _leads.FirstOrDefaultAsync(Arg.Any<ISpecification<Lead>>(), Arg.Any<CancellationToken>()).Returns(lead);
        var handler = new FollowLeadHandler(_leads, _clock, Allowed());

        (await handler.Handle(new FollowLeadCommand(1, 5, LeadStatus.Contacted, "x"), Ct)).Status.ShouldBe(ResultStatus.Conflict);
        var done = await handler.Handle(new FollowLeadCommand(1, 0, LeadStatus.Contacted, "x"), Ct);

        done.IsSuccess.ShouldBeTrue();
        done.Value.Status.ShouldBe(LeadStatus.Contacted);
        await _leads.Received(1).UpdateAsync(lead, Ct);
    }

    [Fact]
    public async Task ErasingALeadDeletesItAtTheRightVersionOnly()
    {
        var lead = Lead.Create(1, "agent-1", new LeadInput("Mona", "01001234567", null, null, "ok", "ar"), _clock.Now, 12);
        _leads.FirstOrDefaultAsync(Arg.Any<ISpecification<Lead>>(), Arg.Any<CancellationToken>()).Returns(lead);
        var handler = new DeleteLeadHandler(_leads, Allowed());

        (await handler.Handle(new DeleteLeadCommand(1, 3), Ct)).Status.ShouldBe(ResultStatus.Conflict);
        (await handler.Handle(new DeleteLeadCommand(1, 0), Ct)).IsSuccess.ShouldBeTrue();
        await _leads.Received(1).DeleteAsync(lead, Ct);
    }

    [Fact]
    public async Task ThePurgeDeletesWhatTheSpecificationFindsAndSaysHowMany()
    {
        var old = Lead.Create(1, "agent-1", new LeadInput("Mona", "01001234567", null, null, "ok", "ar"), _clock.Now.AddMonths(-30), 12);
        _leads.ListAsync(Arg.Any<ISpecification<Lead>>(), Arg.Any<CancellationToken>()).Returns([old]);

        var result = await new PurgeExpiredLeadsHandler(_leads, _clock).Handle(new PurgeExpiredLeadsCommand(), Ct);

        result.Value.Deleted.ShouldBe(1);
        await _leads.Received(1).DeleteRangeAsync(Arg.Any<IEnumerable<Lead>>(), Ct);
    }

    [Theory]
    [InlineData("=HYPERLINK(\"http://x\")", "\"'=HYPERLINK(\"\"http://x\"\")\"")]
    [InlineData("a \"b\", c", "\"a \"\"b\"\", c\"")]
    [InlineData(null, "")]
    public void CsvCellsAreQuotedAndFormulasNeutralised(string? value, string cell) => ExportLeadsHandler.Cell(value).ShouldBe(cell);
}
