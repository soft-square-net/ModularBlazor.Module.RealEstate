using soft.square.net.Module.RealEstate.Pages;

namespace soft.square.net.Module.RealEstate.Tests;

public sealed class PortalAgenciesPageTests : RealEstateTestContext
{
    private IRenderedComponent<PortalAgencies> Loaded()
    {
        var cut = Render<PortalAgencies>();
        cut.WaitForAssertion(() => cut.FindAll("section[data-agency]").Count.ShouldBe(2));
        return cut;
    }

    [Fact]
    public void It_lists_each_agency_with_its_state_problem_and_counts_and_never_a_secret()
    {
        var cut = Loaded();

        var cairo = cut.Find("section[data-agency=cairo-homes]");
        cairo.TextContent.ShouldContain("feed.agency.example");
        cairo.TextContent.ShouldContain("On");
        cairo.TextContent.ShouldContain("12");
        cairo.TextContent.ShouldContain("Saved");           // a secret exists; its value never reaches the page
        var nile = cut.Find("section[data-agency=nile-estates]");
        nile.TextContent.ShouldContain("allowed hosts");
        nile.TextContent.ShouldContain("Off");
        cairo.QuerySelector("[data-action=enable]").ShouldBeNull();    // already on: only "switch off"
        cairo.QuerySelector("[data-action=disable]").ShouldNotBeNull();
        nile.QuerySelector("[data-action=disable]").ShouldBeNull();
    }

    [Fact]
    public void A_connection_test_shows_what_the_feed_said_in_words()
    {
        var cut = Loaded();

        cut.Find("section[data-agency=nile-estates] [data-action=test]").Click();

        cut.WaitForAssertion(() => cut.Find("#mn-portal-test-result").TextContent.ShouldContain("HTTP 401"));
        Api.Calls.ShouldContain(("POST", "/api/realestate/portal/agencies/2/test"));
    }

    [Fact]
    public void Switching_on_without_the_agreement_asks_for_it_and_needs_the_box_ticked()
    {
        var cut = Loaded();

        cut.Find("section[data-agency=nile-estates] [data-action=enable]").Click();

        cut.WaitForAssertion(() => cut.Find("#mn-portal-agreement").TextContent.ShouldContain("I confirm that this agency allowed the portal."));
        cut.Find("#mn-portal-enable-confirm").HasAttribute("disabled").ShouldBeTrue();
        cut.Find("#mn-portal-agree").Change(true);
        cut.Find("#mn-portal-enable-confirm").HasAttribute("disabled").ShouldBeFalse();
        cut.Find("#mn-portal-enable-confirm").Click();
        cut.WaitForAssertion(() => Api.Bodies.ShouldContain(b => b.Contains("\"enabled\":true") && b.Contains("\"acceptAgreement\":true")));
    }

    [Fact]
    public void Switching_off_sends_enabled_false()
    {
        var cut = Loaded();

        cut.Find("section[data-agency=cairo-homes] [data-action=disable]").Click();

        cut.WaitForAssertion(() => Api.Bodies.ShouldContain(b => b.Contains("\"enabled\":false") && b.Contains("\"version\":4")));
    }

    [Fact]
    public void Copying_the_pictures_is_offered_only_while_the_agency_is_off_and_asks_for_its_own_agreement()
    {
        var cut = Loaded();

        cut.Find("section[data-agency=cairo-homes]").QuerySelector("[data-action=copy-on]").ShouldBeNull(); // on: copying is changed while it is off
        cut.Find("section[data-agency=nile-estates] #mn-portal-pictures-2").TextContent.ShouldContain("agency's own server");
        cut.Find("section[data-agency=nile-estates] [data-action=copy-on]").Click();

        cut.WaitForAssertion(() => cut.Find("#mn-portal-copy-agreement").TextContent.ShouldContain("keep copies"));
        cut.Find("#mn-portal-copy-confirm").HasAttribute("disabled").ShouldBeTrue();
        cut.Find("#mn-portal-copy-agree").Change(true);
        cut.Find("#mn-portal-copy-confirm").Click();
        cut.WaitForAssertion(() => Api.Calls.ShouldContain(("POST", "/api/realestate/portal/agencies/2/copy-pictures")));
        Api.Bodies.ShouldContain(b => b.Contains("\"copyPictures\":true") && b.Contains("\"acceptCopyAgreement\":true"));
    }

    [Fact]
    public void The_edit_form_locks_the_connection_of_an_agency_that_is_on_and_keeps_the_secret_field_empty()
    {
        var cut = Loaded();

        cut.Find("section[data-agency=cairo-homes] [data-action=edit]").Click();

        cut.Find("#mn-portal-base").HasAttribute("disabled").ShouldBeTrue();
        cut.Find("#mn-portal-name-en").HasAttribute("disabled").ShouldBeFalse();
        cut.Find("#mn-portal-secret").GetAttribute("value").ShouldBeNullOrEmpty();
        cut.Find("#mn-portal-slug").HasAttribute("disabled").ShouldBeTrue();
    }

    [Fact]
    public void In_arabic_the_texts_are_arabic() => InCulture("ar", () =>
    {
        var cut = Loaded();

        cut.Find("#mn-portal-add").TextContent.Trim().ShouldBe("إضافة وكالة");
        cut.Find("section[data-agency=cairo-homes]").TextContent.ShouldContain("بيوت القاهرة");
        cut.Find("section[data-agency=nile-estates] [data-action=enable]").TextContent.Trim().ShouldBe("تشغيل");
    });
}
