using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Public;

namespace soft.square.net.WebApi.Modules.RealEstate.UnitTests.UseCases;

public sealed class PortalPublicRules
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);

    private static ListingDetails Details() =>
        new("شقة", ListingPurpose.ForSale, "Residential", "Apartment", 1_000_000m, "EGP", BedroomsTotal: 2, LivingArea: 90m, Country: "EG", City: "Cairo", PublicRemarks: "x");

    [Theory]
    [InlineData("cairo-homes", "cairo-homes")]
    [InlineData("a1", "a1")]
    [InlineData("Cairo", null)]
    [InlineData("a b", null)]
    [InlineData("a/b", null)]
    [InlineData("%27", null)]
    [InlineData("", null)]
    public void OnlyARegistrySlugIsAnAgencyName(string slug, string? expected) => PublicAgencies.ValidSlug(slug).ShouldBe(expected);

    [Fact]
    public void TheSearchFormReadsAndWritesTheAgencyAndDropsAnythingElse()
    {
        var form = SearchForm.Parse("agency=Cairo-Homes&city=Giza");
        form.Agency.ShouldBe("cairo-homes");
        form.ToQuery().ShouldBe("city=Giza&agency=cairo-homes");
        SearchForm.Parse("agency=x%20y").Agency.ShouldBeNull();
        SearchForm.Parse("agency=" + new string('a', 41)).Agency.ShouldBeNull();
        SearchForm.Parse(null).Agency.ShouldBeNull();
    }

    [Fact]
    public void AnImportedListingKeepsItsSourceAndALaterRunCanChangeIt()
    {
        var l = Listing.Import("bot", Details(), ListingStatus.Active, Now, null, " agency:one ");
        l.SourceName.ShouldBe("agency:one");
        l.ApplyImport(Details(), ListingStatus.Active, Now);
        l.SourceName.ShouldBe("agency:one"); // not told: unchanged
        l.ApplyImport(Details(), ListingStatus.Active, Now, null, "agency:two");
        l.SourceName.ShouldBe("agency:two");
        Listing.Create("agent", Details(), Now).SourceName.ShouldBeNull();
        Should.Throw<DomainException>(() => Listing.Import("bot", Details(), ListingStatus.Active, Now, null, new string('x', 65)));
    }

    [Fact]
    public void TheAgencyLineEncodesTheNameAndLinksOnlyAnHttpsWebsite()
    {
        var l = Listing.Import("bot", Details(), ListingStatus.Active, Now, null, "agency:x");
        var agency = new PublicAgency("x", "<b>Evil & Co</b>", "010", "http://plain.example", "agency:x");
        var line = PublicHtml.ListedBy("en", "/en/properties", l, new Dictionary<string, PublicAgency> { ["agency:x"] = agency });
        line.ShouldContain("&lt;b&gt;Evil &amp; Co&lt;/b&gt;");
        line.ShouldNotContain("<b>");
        PublicHtml.AgencyContact("en", agency).ShouldNotContain("http://plain.example");
        PublicHtml.AgencyContact("en", agency with { Website = "https://ok.example" }).ShouldContain("href=\"https://ok.example\"");
        PublicHtml.ListedBy("en", "/en/properties", l, null).ShouldBe("");
        PublicHtml.ListedBy("en", "/en/properties", l, new Dictionary<string, PublicAgency>()).ShouldBe("");
    }
}
