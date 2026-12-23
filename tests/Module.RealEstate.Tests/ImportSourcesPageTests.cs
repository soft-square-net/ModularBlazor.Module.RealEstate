using soft.square.net.Module.RealEstate.Pages;

namespace soft.square.net.Module.RealEstate.Tests;

public sealed class ImportSourcesPageTests : RealEstateTestContext
{
    private IRenderedComponent<ImportSources> Loaded()
    {
        var cut = Render<ImportSources>();
        cut.WaitForAssertion(() => Api.Calls.ShouldContain(("GET", "/api/realestate/import/sources")));
        cut.WaitForAssertion(() => cut.FindAll("section[data-source]").Count.ShouldBe(2));
        return cut;
    }

    [Fact]
    public void It_shows_each_source_with_its_state_error_and_skip_reasons()
    {
        var cut = Loaded();

        var nile = cut.Find("section[data-source=nile-mls]");
        nile.TextContent.ShouldContain("mls.example");
        nile.TextContent.ShouldContain("Waiting after 1 failed runs");
        nile.TextContent.ShouldContain("The source answered HTTP 503.");
        nile.TextContent.ShouldContain("abc: no PropertyType");
        nile.TextContent.ShouldContain("40");
        cut.Find("section[data-source=old]").TextContent.ShouldContain("Off");
    }

    [Fact]
    public void In_arabic_the_texts_are_arabic() => InCulture("ar", () =>
    {
        var cut = Loaded();

        cut.Find("section[data-source=old]").TextContent.ShouldContain("متوقف");
        cut.Find("#mn-import-refresh").TextContent.Trim().ShouldBe("تحديث");
    });
}
