using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Public;

namespace soft.square.net.WebApi.Modules.RealEstate.UnitTests.UseCases;

/// <summary>The public search form and the fragments: Arabic digits in and out, encoding, a safe folder.</summary>
public sealed class PublicPages
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ArabicDigitsInTheFormAreReadAsNumbers()
    {
        var form = SearchForm.Parse("purpose=rent&min=%D9%A1%D9%A0%D9%A0%D9%A0%D9%A0&max=%D9%A5%D9%A0%D9%A0%D9%A0%D9%A0&beds=%D9%A2&city=%D8%A7%D9%84%D9%82%D8%A7%D9%87%D8%B1%D8%A9");

        form.Purpose.ShouldBe(ListingPurpose.ForRent);
        form.MinPrice.ShouldBe(10000m);
        form.MaxPrice.ShouldBe(50000m);
        form.MinBedrooms.ShouldBe(2);
        form.City.ShouldBe("القاهرة");
    }

    [Fact]
    public void UnreadableValuesAreLeftOutAndAReversedRangeIsSwapped()
    {
        var form = SearchForm.Parse("purpose=lease&min=abc&max=-5&beds=999&q=a&type=%ZZ");

        form.Purpose.ShouldBeNull();
        form.MinPrice.ShouldBeNull();
        form.MaxPrice.ShouldBeNull();
        form.MinBedrooms.ShouldBeNull();
        form.Text.ShouldBeNull();
        SearchForm.Parse("min=900&max=100").MinPrice.ShouldBe(100m);
    }

    [Fact]
    public void TheCanonicalQueryIsFixedInOrderAndEncoded()
    {
        SearchForm.Parse("q=villa+pool&beds=3&city=Cairo").ToQuery().ShouldBe("city=Cairo&beds=3&q=villa%20pool");
        SearchForm.Parse("").ToQuery().ShouldBe("");
    }

    [Theory]
    [InlineData("/ar/properties", "/ar/properties")]
    [InlineData("//evil.example", "/properties")]
    [InlineData("https://evil.example", "/properties")]
    [InlineData("/a\"b", "/properties")]
    [InlineData(null, "/properties")]
    public void TheFolderIsOnlyEverASiteAddress(string? folder, string expected) => GetPublicPageHandler.SafeFolder(folder).ShouldBe(expected);

    [Fact]
    public void NumbersAreArabicIndicOnArabicPagesOnly()
    {
        PublicHtml.Number("ar", 2500000m).ShouldBe("٢٬٥٠٠٬٠٠٠");
        PublicHtml.Number("en", 2500000m).ShouldBe("2,500,000");
    }

    [Fact]
    public void TheDetailEncodesWhatAnAgentTyped()
    {
        var l = Listing.Create("agent-1", new ListingDetails("<b>شقة</b>", ListingPurpose.ForSale, "Residential", "Apartment", 1_000_000m, "EGP",
            City: "Cairo", PublicRemarks: "<script>alert(1)</script>\nline"), Now);

        var html = PublicHtml.Detail("ar", "/ar/properties", l);

        html.ShouldNotContain("<script");
        html.ShouldContain("&lt;script&gt;");
        html.ShouldContain("<br>");
        html.ShouldContain("جنيه");
    }
}
