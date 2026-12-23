using System.Text.Json;
using soft.square.net.Module.RealEstate.Pages;

namespace soft.square.net.Module.RealEstate.Tests;

/// <summary>The agent's own public-profile page against a fake API (bUnit): consent first, then listed, then withdrawn in two steps. Golden/agent.{culture}.html hold its markup.</summary>
public sealed class AgentPageTests : RealEstateTestContext
{
    private IRenderedComponent<Agent> Loaded(bool listed = false, bool organization = true)
    {
        Api.AgentListed = listed;
        Api.OrganizationInstalled = organization;
        var cut = Render<Agent>();
        cut.WaitForAssertion(() => cut.FindAll("#mn-agent-form, #mn-agent-listed").ShouldNotBeEmpty());
        return cut;
    }

    [Fact]
    public void Not_listed_it_shows_the_consent_text_and_nothing_is_published_yet()
    {
        var cut = Loaded();

        cut.Find("#mn-agent-consent").TextContent.ShouldBe("I agree to show my name and agency as an agent");
        cut.Find("#mn-agent-publish").HasAttribute("disabled").ShouldBeTrue(); // not until they tick "I agree"
        Api.Calls.ShouldNotContain(c => c.Method == "PUT");
    }

    [Fact]
    public void Agreeing_sends_consent_true_the_agency_chosen_and_the_language()
    {
        var cut = Loaded();

        cut.Find("#mn-agent-office").Change("11111111111111111111111111111111");
        cut.Find("#mn-agent-agree").Change(true);
        cut.Find("form.mn-form").Submit();

        cut.WaitForAssertion(() => Api.Calls.ShouldContain(("PUT", "/api/realestate/agent-profile")));
        using var body = JsonDocument.Parse(Api.Bodies.Last());
        body.RootElement.GetProperty("consent").GetBoolean().ShouldBeTrue();
        body.RootElement.GetProperty("officeUnitId").GetGuid().ShouldBe(Guid.Parse("11111111-1111-1111-1111-111111111111"));
        body.RootElement.GetProperty("language").GetString().ShouldBe("en");
        cut.WaitForAssertion(() => cut.Find("#mn-agent-listed"));
    }

    [Fact]
    public void Without_the_organization_module_no_agency_is_offered_and_the_profile_can_still_be_published()
    {
        var cut = Loaded(organization: false);

        cut.FindAll("#mn-agent-office").ShouldBeEmpty();
        cut.Find("#mn-agent-agree").Change(true);
        cut.Find("form.mn-form").Submit();

        cut.WaitForAssertion(() => Api.Calls.ShouldContain(("PUT", "/api/realestate/agent-profile")));
        using var body = JsonDocument.Parse(Api.Bodies.Last());
        body.RootElement.GetProperty("officeUnitId").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public void Listed_it_shows_what_is_public_and_the_consent_given_and_withdrawing_needs_a_second_click()
    {
        var cut = Loaded(listed: true);

        cut.Find("#mn-agent-listed").TextContent.ShouldContain("منى أحمد");
        cut.Find("#mn-agent-listed").TextContent.ShouldContain("أوافق على ظهور اسمي");
        Api.Calls.ShouldNotContain(c => c.Path.Contains("/consent")); // already agreed: no consent text is asked for

        cut.Find("#mn-agent-withdraw").Click();
        Api.Calls.ShouldNotContain(c => c.Method == "DELETE");
        cut.Find("#mn-agent-withdraw-confirm").Click();

        cut.WaitForAssertion(() => Api.Calls.ShouldContain(("DELETE", "/api/realestate/agent-profile")));
    }

    [Fact]
    public void In_arabic_the_consent_text_is_asked_for_in_arabic() => InCulture("ar", () =>
    {
        var cut = Loaded();

        Api.Calls.ShouldContain(("GET", "/api/realestate/agent-profile/consent?language=ar"));
        cut.Find("#mn-agent-publish").TextContent.ShouldBe("أوافق وأريد الظهور");
    });

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void The_page_matches_its_golden_file(string culture) => InCulture(culture, () =>
    {
        var cut = Loaded();

        Golden.Match($"agent.{culture}", cut.Markup);
    });
}
