using soft.square.net.Module.RealEstate.Pages;

namespace soft.square.net.Module.RealEstate.Tests;

/// <summary>
/// The Listings page against a fake API (bUnit): it reads the first page, opens the form, and shows every text in the
/// user's language, with what users type marked dir="auto". Golden/listings.{culture}.html hold its markup.
/// </summary>
public sealed class ListingsPageTests : RealEstateTestContext
{
    private IRenderedComponent<Listings> Loaded()
    {
        var cut = Render<Listings>();
        cut.WaitForAssertion(() => cut.Find(".mn-pager span").TextContent.ShouldNotBeEmpty());
        return cut;
    }

    [Fact]
    public void It_reads_the_first_page_of_listings()
    {
        var cut = Loaded();

        Api.Calls.ShouldBe([("GET", "/api/realestate/listings?page=1&pageSize=20"), ("GET", "/api/realestate/locations"), ("GET", "/api/organization/local/units")]);
        cut.Find(".mn-pager span").TextContent.ShouldBe("Page 1 of 1 (2 listings)");
    }

    [Fact]
    public void New_listing_opens_a_form_with_egypt_defaults_whose_texts_follow_what_is_typed()
    {
        var cut = Loaded();

        cut.FindAll(".mn-actions button").Single(b => b.TextContent == "New listing").Click();

        cut.Find(".mn-card h2").TextContent.ShouldBe("New listing");
        cut.Find("#mn-title").GetAttribute("dir").ShouldBe("auto");
        cut.Find("#mn-city").GetAttribute("dir").ShouldBe("auto");
        cut.Find("#mn-remarks").GetAttribute("dir").ShouldBe("auto");
        cut.Find("#mn-price").GetAttribute("dir").ShouldBe("ltr");
        cut.Find("#mn-currency").GetAttribute("value").ShouldBe("EGP");
        cut.Find("#mn-country").GetAttribute("value").ShouldBe("EG");
        cut.FindAll("#mn-place option").Select(o => o.TextContent.Trim()).ShouldBe(["None", "Cairo", "New Cairo"]);
    }

    [Fact]
    public void In_arabic_every_text_is_arabic() => InCulture("ar", () =>
    {
        var cut = Loaded();

        cut.Find(".mn-pager span").TextContent.ShouldBe("الصفحة 1 من 1 (2 عقار)");
        cut.FindAll(".mn-actions button").Select(b => b.TextContent.Trim()).ShouldBe(["بحث", "عقار جديد"]);
        cut.Find("label[for=mn-filter-status]").TextContent.ShouldBe("الحالة");
        cut.FindAll("#mn-filter-status option").Select(o => o.TextContent.Trim()).ShouldContain("مسودة");
    });

    [Fact]
    public void The_place_choices_are_in_arabic_for_an_arabic_user() => InCulture("ar", () =>
    {
        var cut = Loaded();
        cut.FindAll(".mn-actions button").Last().Click();

        cut.FindAll("#mn-place option").Select(o => o.TextContent.Trim()).ShouldBe(["بلا", "القاهرة", "القاهرة الجديدة"]);
    });

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void The_page_matches_its_golden_file(string culture) => InCulture(culture, () =>
    {
        var cut = Loaded();
        cut.FindAll(".mn-actions button").Last().Click(); // New listing: the form too

        Golden.Match($"listings.{culture}", cut.Markup);
    });
}
