using soft.square.net.Module.RealEstate.Pages;

namespace soft.square.net.Module.RealEstate.Tests;

public sealed class LocationsPageTests : RealEstateTestContext
{
    private IRenderedComponent<Locations> Loaded()
    {
        var cut = Render<Locations>();
        cut.WaitForAssertion(() => Api.Calls.ShouldContain(("GET", "/api/realestate/locations")));
        return cut;
    }

    [Fact]
    public void It_reads_the_places_and_new_city_asks_for_its_governorate()
    {
        var cut = Loaded();

        cut.FindAll(".mn-actions button").Select(b => b.TextContent.Trim()).ShouldBe(["Add Egypt's governorates", "New place"]);
        cut.FindAll(".mn-actions button").Last().Click();
        cut.Find("#mn-kind").Change("1");

        cut.FindAll("#mn-parent option").Select(o => o.TextContent.Trim()).ShouldBe(["Choose", "Cairo"]);
        cut.Find("#mn-name-ar").GetAttribute("dir").ShouldBe("rtl");
        cut.Find("#mn-code").GetAttribute("dir").ShouldBe("ltr");
    }

    [Fact]
    public void In_arabic_the_texts_and_governorates_are_arabic() => InCulture("ar", () =>
    {
        var cut = Loaded();

        cut.FindAll(".mn-actions button").Select(b => b.TextContent.Trim()).ShouldBe(["إضافة محافظات مصر", "مكان جديد"]);
        cut.FindAll(".mn-actions button").Last().Click();
        cut.Find("#mn-kind").Change("1");
        cut.FindAll("#mn-parent option").Select(o => o.TextContent.Trim()).ShouldBe(["اختر", "القاهرة"]);
    });
}
