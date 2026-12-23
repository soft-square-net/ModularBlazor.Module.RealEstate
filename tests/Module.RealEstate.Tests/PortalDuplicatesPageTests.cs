using soft.square.net.Module.RealEstate.Pages;

namespace soft.square.net.Module.RealEstate.Tests;

public sealed class PortalDuplicatesPageTests : RealEstateTestContext
{
    private IRenderedComponent<PortalDuplicates> Loaded()
    {
        var cut = Render<PortalDuplicates>();
        cut.WaitForAssertion(() => cut.FindAll("section[data-group]").Count.ShouldBe(1));
        return cut;
    }

    [Fact]
    public void A_group_lists_its_listings_with_the_agency_and_whether_each_is_hidden()
    {
        var cut = Loaded();

        var first = cut.Find("li[data-listing='11']");
        first.TextContent.ShouldContain("cairo-homes");
        first.QuerySelector(".mn-dup-hide").ShouldNotBeNull();
        var second = cut.Find("li[data-listing='12']");
        second.TextContent.ShouldContain("Hidden on this portal: Duplicate");
        second.QuerySelector(".mn-dup-show").ShouldNotBeNull();
        first.QuerySelector("strong bdi")!.TextContent.ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public void Hiding_sends_the_version_read_and_a_note_and_then_reloads()
    {
        var cut = Loaded();

        cut.Find("li[data-listing='11'] .mn-dup-hide").Click();

        cut.WaitForAssertion(() => Api.Calls.ShouldContain(("POST", "/api/realestate/portal/listings/11/hidden")));
        Api.Bodies.Last(b => b.Contains("hidden")).ShouldContain("\"version\":2");
        Api.Calls.Count(c => c.Item2 == "/api/realestate/portal/duplicates").ShouldBe(2);
    }
}
