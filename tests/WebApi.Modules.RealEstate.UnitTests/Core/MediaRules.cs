using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Public;

namespace soft.square.net.WebApi.Modules.RealEstate.UnitTests.Core;

/// <summary>A listing's media: the address rules, the limits, the order, and how the public page shows them.</summary>
public class MediaRules
{
    private readonly TestClock _clock = new();

    private Listing NewListing() => Listing.Create("agent-1", ListingRules.Details(), _clock.Now);

    [Theory]
    [InlineData("https://cdn.example/a.jpg", true)]
    [InlineData("/api/storage/public/acme/1/a.jpg", true)]
    [InlineData("http://cdn.example/a.jpg", false)]
    [InlineData("//evil.example/a.jpg", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("data:text/html,<script>", false)]
    [InlineData("https://user:pw@cdn.example/a.jpg", false)]
    [InlineData("https://cdn.example/a b.jpg", false)]
    [InlineData("https://cdn.example/a\".jpg", false)]
    [InlineData("/", false)]
    [InlineData("", false)]
    public void OnlyHttpsOrTheSitesOwnAddressesAreMedia(string url, bool expected) => Listing.IsPublicAddress(url).ShouldBe(expected);

    [Fact]
    public void SettingMediaReplacesTheListAndKeepsTheOrderAndBumpsTheVersion()
    {
        var listing = NewListing();
        listing.SetMedia([new(MediaKind.Photo, "https://cdn.example/1.jpg", "f1", "Living room"), new(MediaKind.FloorPlan, "https://cdn.example/p.png")], _clock.Now);
        listing.SetMedia([new(MediaKind.Photo, "https://cdn.example/2.jpg"), new(MediaKind.Photo, "https://cdn.example/3.jpg")], _clock.Now);

        listing.Media.Select(m => m.Url).ShouldBe(["https://cdn.example/2.jpg", "https://cdn.example/3.jpg"]);
        listing.Media.Select(m => m.SortOrder).ShouldBe([0, 1]);
        listing.Version.ShouldBe(2);
    }

    [Fact]
    public void ABadAddressOrTooManyFilesIsRefusedAndNothingChanges()
    {
        var listing = NewListing();
        listing.SetMedia([new(MediaKind.Photo, "https://cdn.example/1.jpg")], _clock.Now);

        Should.Throw<DomainException>(() => listing.SetMedia([new(MediaKind.Photo, "javascript:alert(1)")], _clock.Now));
        Should.Throw<DomainException>(() => listing.SetMedia([.. Enumerable.Range(0, Listing.MaxPhotos + 1).Select(i => new MediaInput(MediaKind.Photo, $"https://cdn.example/{i}.jpg"))], _clock.Now));
        Should.Throw<DomainException>(() => listing.SetMedia([.. Enumerable.Range(0, Listing.MaxOtherMedia + 1).Select(i => new MediaInput(MediaKind.Brochure, $"https://cdn.example/{i}.pdf"))], _clock.Now));
        listing.Media.Count.ShouldBe(1);
        listing.Version.ShouldBe(1);
    }

    [Fact]
    public void AClosedListingCannotChangeItsMedia()
    {
        var listing = NewListing();
        listing.ChangeStatus(ListingStatus.Canceled, null, _clock.Now);

        Should.Throw<DomainException>(() => listing.SetMedia([], _clock.Now));
    }

    [Fact]
    public void ThePublicPageShowsPhotosPlansFilesAndAMapLinkAllEncoded()
    {
        var listing = NewListing();
        listing.SetMedia([
            new(MediaKind.Photo, "https://cdn.example/1.jpg?a=1&b=2", null, "<b>Living</b>"), new(MediaKind.FloorPlan, "https://cdn.example/p.png"),
            new(MediaKind.Brochure, "https://cdn.example/b.pdf")], _clock.Now);

        var html = PublicHtml.Detail("en", "/en/properties", listing);

        html.ShouldContain("class=\"re-gallery\"");
        html.ShouldContain("src=\"https://cdn.example/1.jpg?a=1&amp;b=2\"");
        html.ShouldContain("&lt;b&gt;Living&lt;/b&gt;");
        html.ShouldContain("class=\"re-plans\"");
        html.ShouldContain("href=\"https://cdn.example/b.pdf\"");
        html.ShouldContain("https://www.openstreetmap.org/?mlat=30.0131&amp;mlon=31.4381#map=17/30.0131/31.4381");
        html.ShouldNotContain("<script");
        var ld = PublicHtml.JsonLd("en", "/en/properties", listing);
        ld.ShouldContainKey("image");
        ld.ShouldContainKey("geo");
    }
}
