using Ardalis.Specification;
using soft.square.net.WebApi.Modules.RealEstate.UnitTests.Core;
using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.PortalAgencyAggregate;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Leads;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Portal;

namespace soft.square.net.WebApi.Modules.RealEstate.UnitTests.UseCases;

public sealed class PortalLeadRules
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);

    private static Lead Pending() =>
        Lead.Create(5, "agent", new LeadInput("منى", "01001234567", "m@example.com", "hi", "consent", "ar"), Now, 12, "agency:ax");

    [Fact]
    public void ALeadAboutAnAgencysListingWaitsToBeForwardedAndALocalOneDoesNot()
    {
        var forwarded = Pending();
        forwarded.ForwardStatus.ShouldBe(LeadForwardStatus.Pending);
        forwarded.NextForwardAt.ShouldBe(Now);
        var local = Lead.Create(5, "agent", new LeadInput("منى", "01001234567", null, null, "consent", "ar"), Now, 12);
        local.ForwardStatus.ShouldBe(LeadForwardStatus.None);
        local.NextForwardAt.ShouldBeNull();
        Should.Throw<DomainException>(() => local.ForwardSucceeded(Now));
        Should.Throw<DomainException>(() => local.ForwardFailed("x", false, Now));
    }

    [Fact]
    public void TheBackOffGrowsAndTheAttemptsAreLimited()
    {
        var lead = Pending();
        var waits = new List<TimeSpan>();
        var at = Now;
        for (var i = 1; i < Lead.MaxForwardAttempts; i++)
        {
            lead.ForwardFailed("busy", false, at);
            lead.ForwardStatus.ShouldBe(LeadForwardStatus.Pending);
            waits.Add(lead.NextForwardAt!.Value - at);
        }
        waits.ShouldBe([TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(30), TimeSpan.FromHours(2), TimeSpan.FromHours(6), TimeSpan.FromHours(12), TimeSpan.FromHours(24)]);
        lead.ForwardFailed("busy", false, at);
        lead.ForwardStatus.ShouldBe(LeadForwardStatus.Failed);
        lead.NextForwardAt.ShouldBeNull();
        Should.Throw<DomainException>(() => lead.ForwardFailed("again", false, at)); // not waiting any more
    }

    [Fact]
    public void ADeliveredLeadLosesEveryPersonalFieldButKeepsItsRecord()
    {
        var lead = Pending();
        lead.ForwardFailed(new string('x', 500), false, Now);
        lead.ForwardError!.Length.ShouldBe(Lead.ForwardErrorMaxLength);
        lead.ForwardSucceeded(Now.AddMinutes(1));
        lead.ForwardStatus.ShouldBe(LeadForwardStatus.Delivered);
        (lead.Name, lead.Phone, lead.Email, lead.Message).ShouldBe(("", null, null, null));
        lead.ForwardError.ShouldBeNull();
        lead.ErasedAt.ShouldBe(Now.AddMinutes(1));
        (lead.ListingId, lead.AgentKey, lead.ConsentText, lead.ConsentAt, lead.SourceName).ShouldBe((5, "agent", "consent", Now, "agency:ax"));
        Should.Throw<DomainException>(() => lead.RetryForward(Now)); // delivered: nothing to retry
    }

    [Fact]
    public void TheTwoPartyTextNamesTheAgencyAndFitsTheConsentField()
    {
        var longName = new string('ع', 200);
        foreach (var language in new[] { "ar", "en" })
        {
            var text = LeadConsent.ForAgency(language, 120, longName);
            text.Length.ShouldBeLessThanOrEqualTo(Lead.ConsentMaxLength);
            text.ShouldContain(new string('ع', LeadConsent.AgencyNameMax));
            text.ShouldNotContain(new string('ع', LeadConsent.AgencyNameMax + 1));
        }
        LeadConsent.ForAgency("en", 12, "Cairo Homes").ShouldContain("Cairo Homes");
    }

    private static PortalAgency Agency(string baseUrl) =>
        PortalAgency.Create(new PortalAgencyDetails("ax", "ا", "A", null, null, baseUrl, null, null, null, null, "bot", "EGP", 60), Now);

    [Theory]
    [InlineData("https://feed.agency.example/api/realestate/reso", "https://feed.agency.example/api/realestate/public/leads")]
    [InlineData("https://feed.agency.example/api/realestate/reso/", "https://feed.agency.example/api/realestate/public/leads")]
    [InlineData("https://feed.agency.example/RESO", "https://feed.agency.example/public/leads")]
    [InlineData("https://feed.agency.example:8443/api/realestate/reso", "https://feed.agency.example:8443/api/realestate/public/leads")]
    public void TheLeadAddressSitsNextToTheResoAddress(string baseUrl, string expected) =>
        PortalAgencySource.LeadsUrl(Agency(baseUrl), ["*.agency.example"], out _)!.ToString().ShouldBe(expected);

    [Theory]
    [InlineData("https://feed.agency.example/odata", "ends in /reso")]
    [InlineData("https://elsewhere.example/api/realestate/reso", "allowed hosts")]
    public void AnAddressThatIsNotAnInstanceOfTheModuleOrNotAllowedHasNoLeadAddress(string baseUrl, string reason)
    {
        PortalAgencySource.LeadsUrl(Agency(baseUrl), ["feed.agency.example"], out var problem).ShouldBeNull();
        problem.ShouldContain(reason);
        PortalAgencySource.LeadsUrl(Agency("https://feed.agency.example/api/realestate/reso"), [], out var none).ShouldBeNull();
        none.ShouldContain("allowed hosts");
    }
}

public sealed class PortalSubmitLead
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheHandlerStoresThePortalTextAndTheSourceForAnAgencysListingAndNotesWhereAForwardedLeadCameFrom()
    {
        var now = new TestClock();
        var agency = PortalAgency.Create(new PortalAgencyDetails("cairo", "القاهرة", "Cairo Homes", null, null, "https://feed.agency.example/api/realestate/reso", null, null, null, null, "bot", "EGP", 60), now.Now);
        agency.AcceptAgreement("v", "u", now.Now);
        agency.Enable(now.Now);
        var listing = soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Listing.Import("bot", ListingRules.Details(), soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.ListingStatus.Active, now.Now, null, "agency:cairo");
        var leads = Substitute.For<IRepository<Lead>>();
        leads.CountAsync(Arg.Any<ISpecification<Lead>>(), Arg.Any<CancellationToken>()).Returns(0);
        var listings = Substitute.For<IReadRepository<soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Listing>>();
        listings.FirstOrDefaultAsync(Arg.Any<ISpecification<soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Listing>>(), Arg.Any<CancellationToken>()).Returns(listing);
        var agencies = Substitute.For<IReadRepository<PortalAgency>>();
        agencies.FirstOrDefaultAsync(Arg.Any<ISpecification<PortalAgency>>(), Arg.Any<CancellationToken>()).Returns(agency);
        Lead? stored = null;
        leads.AddAsync(Arg.Do<Lead>(l => stored = l), Arg.Any<CancellationToken>()).Returns(ci => ci.Arg<Lead>());
        var handler = new SubmitLeadHandler(leads, listings, agencies, Substitute.For<soft.square.net.WebApi.Contracts.Messaging.IIntegrationEvents>(),
            Microsoft.Extensions.Options.Options.Create(new soft.square.net.WebApi.Modules.RealEstate.UseCases.RealEstateOptions { LeadRetentionMonths = 12 }), now,
            new LeadMail(Substitute.For<IReadRepository<soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Listing>>(), Microsoft.Extensions.Options.Options.Create(new soft.square.net.WebApi.Modules.RealEstate.UseCases.RealEstateOptions()), Substitute.For<soft.square.net.WebApi.Contracts.Messaging.IIntegrationEvents>()));

        // From a visitor: the portal's two-party text, to be forwarded.
        (await handler.Handle(new SubmitLeadCommand(listing.ListingKey, "Mona", "01001234567", null, null, "en", true, null), Ct)).IsSuccess.ShouldBeTrue();
        stored!.ConsentText.ShouldBe(LeadConsent.ForAgency("en", 12, "Cairo Homes"));
        stored.SourceName.ShouldBe("agency:cairo");
        stored.ForwardStatus.ShouldBe(LeadForwardStatus.Pending);
        stored.Note.ShouldBeNull();

        // The consent endpoint tells a client the same text for that listing, and the default one without it.
        var consent = new GetLeadConsentHandler(Microsoft.Extensions.Options.Options.Create(new soft.square.net.WebApi.Modules.RealEstate.UseCases.RealEstateOptions { LeadRetentionMonths = 12 }), listings, agencies);
        (await consent.Handle(new GetLeadConsentQuery("en", listing.ListingKey), Ct)).Value.Text.ShouldBe(LeadConsent.ForAgency("en", 12, "Cairo Homes"));
        (await consent.Handle(new GetLeadConsentQuery("en"), Ct)).Value.Text.ShouldBe(LeadConsent.For("en", 12));

        // From another portal: the agency's own text, a private note about where it came from.
        await handler.Handle(new SubmitLeadCommand(listing.ListingKey, "Mona", "01001234567", null, null, "en", true, null, "portal:acme", "I agree to X"), Ct);
        stored.Note.ShouldBe("Forwarded from portal:acme. The sender says the visitor accepted this text there: I agree to X");
    }
}
