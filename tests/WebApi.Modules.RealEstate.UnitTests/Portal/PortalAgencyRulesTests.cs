using soft.square.net.WebApi.Modules.RealEstate.Core.PortalAgencyAggregate;

namespace soft.square.net.WebApi.Modules.RealEstate.UnitTests.Portal;

/// <summary>What an agency of the portal registry may and may not do (the aggregate's own rules).</summary>
public sealed class PortalAgencyRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);

    internal static PortalAgencyDetails Details(string slug = "cairo-homes", string? token = "https://id.agency.example/token", int interval = 60) =>
        new(slug, "بيوت القاهرة", "Cairo Homes", "+20 2 1234 5678", "https://cairo-homes.example", "https://feed.agency.example/reso", null, token, "portal", null, "svc-portal", "egp", interval);

    [Fact]
    public void ANewAgencyIsSwitchedOffAndCleanedUp()
    {
        var agency = PortalAgency.Create(Details(), Now);

        agency.Enabled.ShouldBeFalse();
        agency.SourceName.ShouldBe("agency:cairo-homes");
        agency.DefaultCurrency.ShouldBe("EGP");
        agency.HasSecret.ShouldBeFalse();
        agency.AgreementAt.ShouldBeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("a")]
    [InlineData("Cairo")]            // lower case only
    [InlineData("-cairo")]
    [InlineData("cairo homes")]
    [InlineData("cairo/homes")]
    [InlineData("cairo.homes")]
    public void ABadShortNameIsRefused(string slug) => Should.Throw<DomainException>(() => PortalAgency.Create(Details(slug), Now));

    [Theory]
    [InlineData(14)]
    [InlineData(0)]
    [InlineData(7 * 24 * 60 + 1)]
    public void AnIntervalOutsideFifteenMinutesToAWeekIsRefused(int minutes) => Should.Throw<DomainException>(() => PortalAgency.Create(Details(interval: minutes), Now));

    [Theory]
    [InlineData(15)]
    [InlineData(60)]
    [InlineData(7 * 24 * 60)]
    public void TheEdgesOfTheIntervalAreAllowed(int minutes) => PortalAgency.Create(Details(interval: minutes), Now).IntervalMinutes.ShouldBe(minutes);

    [Fact]
    public void AWebsiteMustBeHttps()
    {
        var plain = Details() with { Website = "http://cairo-homes.example" };
        Should.Throw<DomainException>(() => PortalAgency.Create(plain, Now));
    }

    [Fact]
    public void ItCannotBeSwitchedOnBeforeTheAgreementIsAccepted()
    {
        var agency = PortalAgency.Create(Details(), Now);

        Should.Throw<DomainException>(() => agency.Enable(Now));

        agency.AcceptAgreement("2026-12-1", "staff-1", Now);
        agency.Enable(Now);
        agency.Enabled.ShouldBeTrue();
        (agency.AgreementBy, agency.AgreementVersion).ShouldBe(("staff-1", "2026-12-1"));
    }

    [Fact]
    public void SwitchingOffMarksTheListingsToBeTakenDownAndSwitchingOnClearsThat()
    {
        var agency = PortalAgency.Create(Details(), Now);
        agency.AcceptAgreement("v", "staff-1", Now);
        agency.Enable(Now);

        agency.Disable(Now);
        (agency.Enabled, agency.TakeDownPending).ShouldBe((false, true));

        agency.Enable(Now);
        (agency.Enabled, agency.TakeDownPending).ShouldBe((true, false));
    }

    [Fact]
    public void TheConnectionCannotChangeWhileSwitchedOnButTheNamesCan()
    {
        var agency = PortalAgency.Create(Details(), Now);
        agency.AcceptAgreement("v", "staff-1", Now);
        agency.Enable(Now);

        Should.Throw<DomainException>(() => agency.Update(Details() with { BaseUrl = "https://other.agency.example/reso" }, Now));

        agency.Update(Details() with { NameEn = "Cairo Homes Ltd", IntervalMinutes = 30 }, Now);
        (agency.NameEn, agency.IntervalMinutes).ShouldBe(("Cairo Homes Ltd", 30));
    }

    [Fact]
    public void TheShortNameNeverChanges()
    {
        var agency = PortalAgency.Create(Details(), Now);
        Should.Throw<DomainException>(() => agency.Update(Details("other-name"), Now));
    }

    [Fact]
    public void AnAgencyThatIsOnCannotBeDeletedAndADeletedOneCannotBeEdited()
    {
        var agency = PortalAgency.Create(Details(), Now);
        agency.AcceptAgreement("v", "staff-1", Now);
        agency.Enable(Now);
        Should.Throw<DomainException>(() => agency.Delete(Now));

        agency.Disable(Now);
        agency.Delete(Now);
        agency.IsDeleted.ShouldBeTrue();
        Should.Throw<DomainException>(() => agency.Update(Details(), Now));
        Should.Throw<DomainException>(() => agency.Enable(Now));

        agency.Restore(Now);
        agency.IsDeleted.ShouldBeFalse();
        agency.Enabled.ShouldBeFalse();                                   // it comes back switched off
    }

    [Fact]
    public void RemovingTheSignInAddressRemovesTheSavedSecret()
    {
        var agency = PortalAgency.Create(Details(), Now);
        agency.SetProtectedSecret("protected-text", Now);
        agency.HasSecret.ShouldBeTrue();

        agency.Update(Details(token: null), Now);                         // an open feed has no client

        agency.HasSecret.ShouldBeFalse();
    }
}
