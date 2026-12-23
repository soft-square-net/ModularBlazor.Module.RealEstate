using Mediator;
using Ardalis.Result;
using soft.square.net.WebApi.SharedKernel;
using Ardalis.Specification;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.UnitTests.Core;
using soft.square.net.WebApi.Modules.RealEstate.UseCases;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Leads;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Public;

namespace soft.square.net.WebApi.Modules.RealEstate.UnitTests.UseCases;

/// <summary>The enquiry form on a listing's page (shown, posted, answered) and the job that deletes old enquiries.</summary>
public class LeadFormAndJob
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly IReadRepository<Listing> _listings = Substitute.For<IReadRepository<Listing>>();
    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly RealEstateOptions _settings = new() { LeadForm = true, LeadRetentionMonths = 12, PrivacyUrl = "/privacy" };

    private static Listing OnMarket(int id = 5)
    {
        var l = Listing.Create("agent-9", ListingRules.Details(), TestClock.Start);
        typeof(Listing).GetProperty(nameof(Listing.Id))!.SetValue(l, id);
        typeof(Listing).GetProperty(nameof(Listing.Status))!.SetValue(l, ListingStatus.Active);
        return l;
    }

    private PostPublicFormHandler Poster(Listing? listing)
    {
        _listings.FirstOrDefaultAsync(Arg.Any<ISpecification<Listing>>(), Arg.Any<CancellationToken>()).Returns(listing);
        return new(_listings, NoAgencies(), _sender, Options.Create(_settings));
    }

    private static Dictionary<string, string> Fields(Listing l, string consent = "on") => new()
    {
        ["listing"] = l.ListingKey.ToString(), ["name"] = "منى", ["phone"] = "01001234567", ["message"] = "هل ما زالت متاحة؟", ["consent"] = consent, ["website"] = ""
    };

    internal static IReadRepository<soft.square.net.WebApi.Modules.RealEstate.Core.PortalAgencyAggregate.PortalAgency> NoAgencies()
    {
        var agencies = Substitute.For<IReadRepository<soft.square.net.WebApi.Modules.RealEstate.Core.PortalAgencyAggregate.PortalAgency>>();
        agencies.ListAsync(Arg.Any<ISpecification<soft.square.net.WebApi.Modules.RealEstate.Core.PortalAgencyAggregate.PortalAgency>>(), Arg.Any<CancellationToken>()).Returns(new List<soft.square.net.WebApi.Modules.RealEstate.Core.PortalAgencyAggregate.PortalAgency>());
        return agencies;
    }

    [Fact]
    public async Task TheDetailPageShowsTheFormOnlyWhenTheSettingIsOn()
    {
        var l = OnMarket();
        _listings.FirstOrDefaultAsync(Arg.Any<ISpecification<Listing>>(), Arg.Any<CancellationToken>()).Returns(l);

        var on = (await new GetPublicPageHandler(_listings, NoAgencies(), Options.Create(_settings)).Handle(new GetPublicPageQuery("ar", "/ar/properties", "5", 1, null), Ct)).Value;
        var off = (await new GetPublicPageHandler(_listings, NoAgencies(), Options.Create(new RealEstateOptions())).Handle(new GetPublicPageQuery("ar", "/ar/properties", "5", 1, null), Ct)).Value;

        on.Html.ShouldContain("<form method=\"post\" action=\"/ar/properties/5/inquire\"");
        on.Html.ShouldContain(LeadConsent.For("ar", 12));
        on.Html.ShouldContain("href=\"/privacy\"");
        on.Html.ShouldContain($"name=\"listing\" value=\"{l.ListingKey}\"");
        on.Html.ShouldNotContain("checked");
        on.Html.ShouldContain("<div hidden aria-hidden=\"true\">");
        off.Html.ShouldNotContain("<form method=\"post\"");
    }

    [Fact]
    public async Task AnEnquiryIsSubmittedThroughTheSameCommandAsTheApiAndThanksTheVisitor()
    {
        var l = OnMarket();
        SubmitLeadCommand? sent = null;
        _sender.Send(Arg.Do<SubmitLeadCommand>(c => sent = c), Arg.Any<CancellationToken>()).Returns(new ValueTask<Result<LeadReceipt>>(new LeadReceipt(true)));

        var page = (await Poster(l).Handle(new PostPublicFormCommand("ar", "/ar/properties", "5/inquire", Fields(l)), Ct)).Value;

        page.Status.ShouldBe(200);
        page.NoIndex.ShouldBeTrue();
        page.Html.ShouldContain("شكراً");
        sent.ShouldNotBeNull();
        sent.ListingKey.ShouldBe(l.ListingKey);
        sent.Name.ShouldBe("منى");
        sent.Consent.ShouldBeTrue();
        sent.Language.ShouldBe("ar");
    }

    [Fact]
    public async Task WithoutTheTickTheFormComesBackWithWhatTheVisitorTypedAndNothingIsSent()
    {
        var l = OnMarket();
        _sender.Send(Arg.Any<SubmitLeadCommand>(), Arg.Any<CancellationToken>())
            .Returns(new ValueTask<Result<LeadReceipt>>(Result<LeadReceipt>.Invalid(new ValidationError("Consent", "x"))));

        var page = (await Poster(l).Handle(new PostPublicFormCommand("en", "/en/properties", "5/inquire", Fields(l, consent: "")), Ct)).Value;

        page.Status.ShouldBe(400);
        page.Html.ShouldContain("Tick the consent box");
        page.Html.ShouldContain("value=\"منى\"");
        page.Html.ShouldNotContain("شكراً");
    }

    [Fact]
    public async Task ABadPhoneComesBackAsAFormInTheVisitorsLanguage()
    {
        var l = OnMarket();
        _sender.Send(Arg.Any<SubmitLeadCommand>(), Arg.Any<CancellationToken>()).Returns<ValueTask<Result<LeadReceipt>>>(_ => throw new DomainException("The phone number is not valid (7 to 15 digits)."));

        var ar = (await Poster(l).Handle(new PostPublicFormCommand("ar", "/ar/properties", "5/inquire", Fields(l)), Ct)).Value;
        var en = (await Poster(l).Handle(new PostPublicFormCommand("en", "/en/properties", "5/inquire", Fields(l)), Ct)).Value;

        ar.Status.ShouldBe(400);
        ar.Html.ShouldContain("تحقق من البيانات");
        en.Html.ShouldContain("The phone number is not valid");
    }

    [Fact]
    public async Task TooManyEnquiriesAreAnAnswerPageWithStatus429()
    {
        var l = OnMarket();
        _sender.Send(Arg.Any<SubmitLeadCommand>(), Arg.Any<CancellationToken>()).Returns(new ValueTask<Result<LeadReceipt>>(Result<LeadReceipt>.Unavailable("busy")));

        (await Poster(l).Handle(new PostPublicFormCommand("en", "/en/properties", "5/inquire", Fields(l)), Ct)).Value.Status.ShouldBe(429);
    }

    [Theory]
    [InlineData("5/inquire", false)] // the form is switched off
    [InlineData("5", true)]
    [InlineData("5/other", true)]
    [InlineData("x/inquire", true)]
    [InlineData("5/inquire/more", true)]
    public async Task OtherAddressesAndASwitchedOffFormAreNotFound(string path, bool on)
    {
        _settings.LeadForm = on;
        var l = OnMarket();

        (await Poster(l).Handle(new PostPublicFormCommand("en", "/en/properties", path, Fields(l)), Ct)).Status.ShouldBe(ResultStatus.NotFound);
        await _sender.DidNotReceiveWithAnyArgs().Send(default(SubmitLeadCommand)!, Ct);
    }

    [Fact]
    public async Task AKeyThatIsNotTheListingsOrAListingNotOnTheMarketIsNotFound()
    {
        var l = OnMarket();
        var wrong = Fields(l);
        wrong["listing"] = Guid.NewGuid().ToString();
        (await Poster(l).Handle(new PostPublicFormCommand("en", "/en/properties", "5/inquire", wrong), Ct)).Status.ShouldBe(ResultStatus.NotFound);
        (await Poster(null).Handle(new PostPublicFormCommand("en", "/en/properties", "5/inquire", Fields(l)), Ct)).Status.ShouldBe(ResultStatus.NotFound);
        await _sender.DidNotReceiveWithAnyArgs().Send(default(SubmitLeadCommand)!, Ct);
    }

    [Theory]
    [InlineData("/privacy", true)]
    [InlineData("https://example.com/privacy", true)]
    [InlineData("//evil.example", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("http://example.com", false)]
    public void OnlyTheSitesOwnOrHttpsPrivacyAddressesAreLinked(string url, bool linked) => PublicHtml.IsSafeLink(url).ShouldBe(linked);

    private static TenantInfo Tenant(string id, TenantStatus status = TenantStatus.Active) => new(id, id, status, [], "", "");

    private (LeadRetentionJob Job, ITenantScopeInitializer Initializer) Job(params TenantInfo[] tenants)
    {
        var directory = Substitute.For<ITenantDirectory>();
        directory.All.Returns(tenants);
        var initializer = Substitute.For<ITenantScopeInitializer>();
        var services = new ServiceCollection().AddSingleton(initializer).AddSingleton(_sender).BuildServiceProvider();
        return (new LeadRetentionJob(directory, services, Options.Create(_settings), NullLogger<LeadRetentionJob>.Instance), initializer);
    }

    [Fact]
    public async Task TheJobPurgesEveryActiveTenantAndSkipsTheSuspendedOne()
    {
        _sender.Send(Arg.Any<PurgeExpiredLeadsCommand>(), Arg.Any<CancellationToken>()).Returns(new ValueTask<Result<PurgeResult>>(new PurgeResult(3)));
        var (job, initializer) = Job(Tenant("a"), Tenant("b", TenantStatus.Suspended), Tenant("c"));

        (await job.RunOnceAsync(Ct)).ShouldBe(6);

        initializer.ReceivedWithAnyArgs(2).Use(default!, default!);
        initializer.Received(1).Use(Arg.Is<TenantInfo>(t => t.Id == "a"), Arg.Any<string>());
        initializer.DidNotReceive().Use(Arg.Is<TenantInfo>(t => t.Id == "b"), Arg.Any<string>());
    }

    [Fact]
    public async Task AFullRoundIsFollowedByAnotherUntilOneIsShort()
    {
        var rounds = new Queue<int>([PurgeExpiredLeadsCommand.Max, PurgeExpiredLeadsCommand.Max, 7]);
        _sender.Send(Arg.Any<PurgeExpiredLeadsCommand>(), Arg.Any<CancellationToken>()).Returns(_ => new ValueTask<Result<PurgeResult>>(new PurgeResult(rounds.Dequeue())));

        (await Job(Tenant("a")).Job.RunOnceAsync(Ct)).ShouldBe(2 * PurgeExpiredLeadsCommand.Max + 7);
    }

    [Fact]
    public async Task ATenantThatFailsIsLoggedAndTheOthersStillRun()
    {
        var calls = 0;
        _sender.Send(Arg.Any<PurgeExpiredLeadsCommand>(), Arg.Any<CancellationToken>()).Returns(_ =>
            ++calls == 1 ? throw new InvalidOperationException("database is down") : new ValueTask<Result<PurgeResult>>(new PurgeResult(4)));

        (await Job(Tenant("a"), Tenant("b")).Job.RunOnceAsync(Ct)).ShouldBe(4);
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(-3, null)]
    [InlineData(6, 6)]
    [InlineData(1000, 168)]
    public void TheIntervalIsClampedAndZeroSwitchesTheJobOff(int hours, int? expected)
    {
        var interval = LeadRetentionJob.Interval(new RealEstateOptions { LeadPurgeIntervalHours = hours });
        if (expected is null) interval.ShouldBeNull();
        else interval!.Value.TotalHours.ShouldBe(expected.Value);
    }
}
