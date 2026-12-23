using Microsoft.Extensions.Options;
using NSubstitute;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Modules.RealEstate.Core.ImportAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.PortalAgencyAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data;
using soft.square.net.WebApi.Modules.RealEstate.UseCases;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Import;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Leads;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Public;

namespace soft.square.net.WebApi.Modules.RealEstate.IntegrationTests.Data;

/// <summary>An enquiry about an agency's listing on a portal, against a real database (SQLite): the two-party consent, the forwarder with a fake agency, the erase.</summary>
public sealed class PortalLeadsOnDatabase : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static IAccessScopes AllowAll()
    {
        var access = Substitute.For<IAccessScopes>();
        access.HasPermissionAsync(Arg.Any<string>(), Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>()).Returns(true);
        return access;
    }
    private readonly RealEstateDatabase _database = new();
    private readonly TestClock _clock = new(Now);
    private readonly IIntegrationEvents _events = Substitute.For<IIntegrationEvents>();
    private readonly FakeSink _sink = new();
    private readonly Guid _agencyKey = Guid.NewGuid();
    private readonly ImportOptions _import = new() { AllowedHosts = ["feed.agency.example"] };

    public void Dispose() => _database.Dispose();

    private sealed class FakeSink : ILeadSink
    {
        public List<(Uri Url, string? Tenant, ForwardedLead Lead)> Sent { get; } = [];
        public Func<LeadSendResult> Answer { get; set; } = () => LeadSendResult.Ok;

        public Task<LeadSendResult> SendAsync(Uri url, string? remoteTenant, ForwardedLead lead, CancellationToken ct)
        {
            Sent.Add((url, remoteTenant, lead));
            return Task.FromResult(Answer());
        }
    }

    private static ListingDetails Details(string title) =>
        new(title, ListingPurpose.ForSale, "Residential", "Apartment", 2_000_000m, "EGP", BedroomsTotal: 3, LivingArea: 120m, Country: "EG", City: "Cairo", PublicRemarks: "x");

    private async Task<(Listing Portal, Listing Own)> SetUpAsync(bool agencyOn = true, string baseUrl = "https://feed.agency.example/api/realestate/reso")
    {
        await using var context = _database.For("acme");
        var agency = PortalAgency.Create(new PortalAgencyDetails("cairo", "القاهرة للعقارات", "Cairo Homes", null, null, baseUrl, "agency-tenant", null, null, null, "bot", "EGP", 60), Now);
        if (agencyOn) { agency.AcceptAgreement("v", "u", Now); agency.Enable(Now); }
        await new EfRepository<PortalAgency>(context).AddAsync(agency, Ct);
        var portal = await new EfRepository<Listing>(context).AddAsync(Listing.Import("bot", Details("Theirs"), ListingStatus.Active, Now, null, "agency:cairo"), Ct);
        await new EfRepository<ImportedListing>(context).AddAsync(ImportedListing.Create("agency:cairo", _agencyKey.ToString(), portal.Id, Now, "h", Now), Ct);
        var own = Listing.Create("agent-1", Details("Ours"), Now);
        own.ChangeStatus(ListingStatus.Active, null, Now);
        own = await new EfRepository<Listing>(context).AddAsync(own, Ct);
        return (portal, own);
    }

    /// <summary>What the submit handler does (the rate limit it also checks compares times, which SQLite cannot do; it is covered with the handler's own tests).</summary>
    private async Task SubmitAsync(Listing listing, string language = "en")
    {
        await using var context = _database.For("acme");
        var route = await LeadRoute.ForAsync(listing, language, 12, new EfRepository<PortalAgency>(context), Ct);
        var lead = Lead.Create(listing.Id, listing.ListAgentKey, new LeadInput("منى", "01001234567", "mona@example.com", "هل متاحة؟", route.Consent, language), _clock.GetUtcNow(), 12, route.SourceName);
        await new EfRepository<Lead>(context).AddAsync(lead, Ct);
    }

    private async Task<int> ForwardAsync()
    {
        await using var context = _database.For("acme");
        var tenant = Substitute.For<ITenantContext>();
        tenant.Tenant.Returns(new TenantInfo("acme", "acme", TenantStatus.Active, [], "", ""));
        var forwarder = new LeadForwarder(new EfRepository<Lead>(context), new EfRepository<Listing>(context), new EfRepository<ImportedListing>(context),
            new EfRepository<PortalAgency>(context), _sink, new TestOptions(_import), tenant, _clock);
        return await forwarder.ForwardDueAsync(Ct);
    }

    private sealed class TestOptions(ImportOptions value) : IOptionsMonitor<ImportOptions>
    {
        public ImportOptions CurrentValue => value;
        public ImportOptions Get(string? name) => value;
        public IDisposable? OnChange(Action<ImportOptions, string?> listener) => null;
    }

    private async Task<Lead> LeadAsync(int id)
    {
        await using var context = _database.For("acme");
        return (await new EfRepository<Lead>(context).FirstOrDefaultAsync(new LeadReadByIdSpec(id), Ct))!;
    }

    [Fact]
    public async Task AnEnquiryAboutAnAgencysListingStoresTheTwoPartyTextAndWaitsToBeForwarded()
    {
        var (portal, own) = await SetUpAsync();
        await SubmitAsync(portal);
        await SubmitAsync(own);

        var theirs = await LeadAsync(1);
        theirs.SourceName.ShouldBe("agency:cairo");
        theirs.ForwardStatus.ShouldBe(LeadForwardStatus.Pending);
        theirs.ConsentText.ShouldContain("Cairo Homes");
        theirs.ConsentText.ShouldContain("deletes its copy");
        var ours = await LeadAsync(2);
        ours.ForwardStatus.ShouldBe(LeadForwardStatus.None);
        ours.ConsentText.ShouldBe(LeadConsent.For("en", 12));

        // The page shows the same text the lead stores.
        await using var context = _database.For("acme");
        var route = await LeadRoute.ForAsync(portal, "ar", 12, new EfRepository<PortalAgency>(context), Ct);
        route.Consent.ShouldContain("القاهرة للعقارات");
        route.Consent.Length.ShouldBeLessThanOrEqualTo(Lead.ConsentMaxLength);
    }

    [Fact]
    public async Task ForwardingPostsToTheAgencyWithItsOwnKeyAndThenErasesTheContactDetails()
    {
        var (portal, _) = await SetUpAsync();
        await SubmitAsync(portal);

        (await ForwardAsync()).ShouldBe(1);

        var sent = _sink.Sent.Single();
        sent.Url.ToString().ShouldBe("https://feed.agency.example/api/realestate/public/leads");
        sent.Tenant.ShouldBe("agency-tenant");
        sent.Lead.ListingKey.ShouldBe(_agencyKey);
        sent.Lead.Name.ShouldBe("منى");
        sent.Lead.Email.ShouldBe("mona@example.com");
        sent.Lead.From.ShouldBe("portal:acme");

        var lead = await LeadAsync(1);
        lead.ForwardStatus.ShouldBe(LeadForwardStatus.Delivered);
        lead.ForwardedAt.ShouldBe(Now);
        lead.ErasedAt.ShouldBe(Now);
        (lead.Name, lead.Phone, lead.Email, lead.Message, lead.Note).ShouldBe(("", null, null, null, null));
        lead.ConsentText.ShouldContain("Cairo Homes"); // the consent record stays
        (await ForwardAsync()).ShouldBe(0); // nothing is sent twice
        _sink.Sent.Count.ShouldBe(1);
    }

    [Fact]
    public async Task ATemporaryFailureIsRetriedWithABackOffAndGivenUpAfterTheLastAttempt()
    {
        var (portal, _) = await SetUpAsync();
        await SubmitAsync(portal);
        _sink.Answer = () => LeadSendResult.Retry("The agency is busy (HTTP 503).");

        (await ForwardAsync()).ShouldBe(0);
        var first = await LeadAsync(1);
        first.ForwardStatus.ShouldBe(LeadForwardStatus.Pending);
        first.ForwardAttempts.ShouldBe(1);
        first.NextForwardAt.ShouldBe(Now + TimeSpan.FromMinutes(1));
        first.ForwardError.ShouldBe("The agency is busy (HTTP 503).");
        first.Name.ShouldBe("منى"); // not erased: the agency has not got it

        await ForwardAsync();
        _sink.Sent.Count.ShouldBe(1); // not due yet

        for (var i = 2; i <= Lead.MaxForwardAttempts; i++)
        {
            _clock.Advance(TimeSpan.FromDays(2));
            await ForwardAsync();
        }
        var last = await LeadAsync(1);
        last.ForwardStatus.ShouldBe(LeadForwardStatus.Failed);
        last.ForwardAttempts.ShouldBe(Lead.MaxForwardAttempts);
        last.NextForwardAt.ShouldBeNull();
        last.Name.ShouldBe("منى"); // staff can still answer the visitor
        _sink.Sent.Count.ShouldBe(Lead.MaxForwardAttempts);

        // Staff try again: it is due at once, and this time the agency accepts.
        await using (var context = _database.For("acme"))
        {
            var retry = await new RetryLeadForwardHandler(new EfRepository<Lead>(context), _clock, AllowAll()).Handle(new RetryLeadForwardCommand(1, last.Version), Ct);
            retry.Value.ForwardStatus.ShouldBe(LeadForwardStatus.Pending);
        }
        _sink.Answer = () => LeadSendResult.Ok;
        (await ForwardAsync()).ShouldBe(1);
        (await LeadAsync(1)).ForwardStatus.ShouldBe(LeadForwardStatus.Delivered);
    }

    [Fact]
    public async Task APermanentRefusalStopsAtOnceAndKeepsTheContactDetails()
    {
        var (portal, _) = await SetUpAsync();
        await SubmitAsync(portal);
        _sink.Answer = () => LeadSendResult.Refused("The agency no longer lists this property.");

        await ForwardAsync();

        var lead = await LeadAsync(1);
        lead.ForwardStatus.ShouldBe(LeadForwardStatus.Failed);
        lead.ForwardAttempts.ShouldBe(1);
        lead.ForwardError.ShouldBe("The agency no longer lists this property.");
        lead.Email.ShouldBe("mona@example.com");

        await using var context = _database.For("acme");
        // Only a lead that was not delivered can be tried again, at the version read.
        var stale = await new RetryLeadForwardHandler(new EfRepository<Lead>(context), _clock, AllowAll()).Handle(new RetryLeadForwardCommand(1, lead.Version + 5), Ct);
        stale.Status.ShouldBe(Ardalis.Result.ResultStatus.Conflict);
    }

    [Theory]
    [InlineData(false, "https://feed.agency.example/api/realestate/reso", "switched off")]
    [InlineData(true, "https://feed.agency.example/odata", "ends in /reso")]
    [InlineData(true, "https://other.example/api/realestate/reso", "allowed hosts")]
    public async Task AnAgencyThatCannotBeUsedMakesTheLeadNotDeliveredWithTheReasonAndSendsNothing(bool on, string baseUrl, string reason)
    {
        var (portal, _) = await SetUpAsync(on, baseUrl);
        await SubmitAsync(portal); // submitted while the agency state is as set up; a switched-off agency makes the listing local
        if (!on)
        {
            // Switched off: the listing is not the portal's to forward, so the enquiry is the portal's own (no forwarding at all).
            (await LeadAsync(1)).ForwardStatus.ShouldBe(LeadForwardStatus.None);
            return;
        }
        await ForwardAsync();
        var lead = await LeadAsync(1);
        lead.ForwardStatus.ShouldBe(LeadForwardStatus.Failed);
        lead.ForwardError.ShouldContain(reason);
        _sink.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task AnAgencySwitchedOffAfterTheEnquiryMakesItNotDelivered()
    {
        var (portal, _) = await SetUpAsync();
        await SubmitAsync(portal);
        await using (var context = _database.For("acme"))
        {
            var repo = new EfRepository<PortalAgency>(context);
            var agency = (await repo.ListAsync(new Core.PortalAgencyAggregate.Specifications.EnabledPortalAgenciesSpec(), Ct)).Single();
            agency.Disable(Now);
            await repo.UpdateAsync(agency, Ct);
        }
        await ForwardAsync();
        var lead = await LeadAsync(1);
        lead.ForwardStatus.ShouldBe(LeadForwardStatus.Failed);
        lead.ForwardError.ShouldContain("switched off");
        _sink.Sent.ShouldBeEmpty();
    }
}
