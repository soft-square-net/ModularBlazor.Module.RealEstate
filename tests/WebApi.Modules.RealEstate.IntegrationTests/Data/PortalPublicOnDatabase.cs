using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.Core.PortalAgencyAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Public;

namespace soft.square.net.WebApi.Modules.RealEstate.IntegrationTests.Data;

/// <summary>What a visitor sees of a portal agency's listings, against a real database (SQLite): attribution, the agency filter, the agency pages, the feed.</summary>
public sealed class PortalPublicOnDatabase : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly RealEstateDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private static ListingDetails Details(string title) =>
        new(title, ListingPurpose.ForSale, "Residential", "Apartment", 2_000_000m, "EGP", BedroomsTotal: 3, LivingArea: 120m, Country: "EG", City: "Cairo", PublicRemarks: "x");

    private async Task<PortalAgency> AgencyAsync(string slug, string nameAr, string nameEn, bool enabled = true, string? website = "https://cairo.example", string tenant = "acme")
    {
        await using var context = _database.For(tenant);
        var agency = PortalAgency.Create(new PortalAgencyDetails(slug, nameAr, nameEn, "0100", website, "https://feed.agency.example", null, null, null, null, "bot", "EGP", 60), Now);
        if (enabled) { agency.AcceptAgreement("v", "u", Now); agency.Enable(Now); }
        return await new EfRepository<PortalAgency>(context).AddAsync(agency, Ct);
    }

    private async Task<Listing> ListingAsync(string title, string? source, string tenant = "acme")
    {
        await using var context = _database.For(tenant);
        var listing = source is null ? Listing.Create("agent-1", Details(title), Now) : Listing.Import("bot", Details(title), ListingStatus.Active, Now, null, source);
        if (source is null) listing.ChangeStatus(ListingStatus.Active, null, Now);
        return await new EfRepository<Listing>(context).AddAsync(listing, Ct);
    }

    private GetPublicPageHandler Handler(Infrastructure.Data.RealEstateDbContext context) =>
        new(new EfRepository<Listing>(context), new EfRepository<PortalAgency>(context));

    [Fact]
    public async Task AnAgencysListingSaysWhoListedItAndTheJsonLdNamesTheSeller()
    {
        await AgencyAsync("cairo-homes", "القاهرة للعقارات", "Cairo Homes");
        var theirs = await ListingAsync("Theirs", "agency:cairo-homes");
        var ours = await ListingAsync("Ours", null);

        await using var context = _database.For("acme");
        var detail = (await Handler(context).Handle(new("en", "/en/properties", theirs.Id.ToString(), 1, null), Ct)).Value;
        detail.Html.ShouldContain("Listed by <a href=\"/en/properties/agencies/cairo-homes\">Cairo Homes</a>");
        detail.Html.ShouldContain("href=\"https://cairo.example\"");
        var offer = (IReadOnlyDictionary<string, object?>)detail.JsonLd[0]["offers"]!;
        var seller = (IReadOnlyDictionary<string, object?>)offer["seller"]!;
        seller["name"].ShouldBe("Cairo Homes");
        seller["@type"].ShouldBe("RealEstateAgent");

        var arabic = (await Handler(context).Handle(new("ar", "/ar/properties", theirs.Id.ToString(), 1, null), Ct)).Value;
        arabic.Html.ShouldContain("معروض من <a href=\"/ar/properties/agencies/cairo-homes\">القاهرة للعقارات</a>");

        var own = (await Handler(context).Handle(new("en", "/en/properties", ours.Id.ToString(), 1, null), Ct)).Value;
        own.Html.ShouldNotContain("Listed by");
        ((IReadOnlyDictionary<string, object?>)own.JsonLd[0]["offers"]!).ContainsKey("seller").ShouldBeFalse();
    }

    [Fact]
    public async Task TheSearchCanBeNarrowedToOneAgencyAndShowsTheLineOnItsCards()
    {
        await AgencyAsync("cairo-homes", "ا", "Cairo Homes");
        await AgencyAsync("giza-homes", "ب", "Giza Homes");
        var a = await ListingAsync("A", "agency:cairo-homes");
        var b = await ListingAsync("B", "agency:giza-homes");
        var own = await ListingAsync("Own", null);

        await using var context = _database.For("acme");
        var all = (await Handler(context).Handle(new("en", "/en/properties", "", 1, null), Ct)).Value;
        all.Html.ShouldContain($"/en/properties/{a.Id}");
        all.Html.ShouldContain($"/en/properties/{own.Id}");
        all.Html.ShouldContain("Listed by <a href=\"/en/properties/agencies/giza-homes\">Giza Homes</a>");

        var cairo = (await Handler(context).Handle(new("en", "/en/properties", "", 1, "agency=cairo-homes"), Ct)).Value;
        cairo.Html.ShouldContain($"/en/properties/{a.Id}");
        cairo.Html.ShouldNotContain($"/en/properties/{b.Id}");
        cairo.Html.ShouldNotContain($"/en/properties/{own.Id}");
        cairo.Html.ShouldContain("name=\"agency\" value=\"cairo-homes\""); // the filter survives the next search
        cairo.NoIndex.ShouldBeTrue();

        // Not a name the registry could hold: the filter is ignored, never an error or a query on it.
        var bad = (await Handler(context).Handle(new("en", "/en/properties", "", 1, "agency=%27%3Bdrop"), Ct)).Value;
        bad.Html.ShouldContain($"/en/properties/{own.Id}");
    }

    [Fact]
    public async Task TheAgenciesPagesListOnlyAgenciesThatAreOnAndShowTheirListings()
    {
        await AgencyAsync("cairo-homes", "ا", "Cairo Homes");
        await AgencyAsync("off-agency", "ب", "Off Agency", enabled: false);
        await AgencyAsync("other-tenant", "ج", "Other", tenant: "globex");
        var a = await ListingAsync("A", "agency:cairo-homes");
        await ListingAsync("Own", null);

        await using var context = _database.For("acme");
        var list = (await Handler(context).Handle(new("en", "/en/properties", "agencies", 1, null), Ct)).Value;
        list.Html.ShouldContain("Cairo Homes");
        list.Html.ShouldNotContain("Off Agency");
        list.Html.ShouldNotContain("Other");
        list.Description.ShouldBe("1 agencies");

        var page = (await Handler(context).Handle(new("en", "/en/properties", "agencies/cairo-homes", 1, null), Ct)).Value;
        page.Title.ShouldBe("Cairo Homes");
        page.Html.ShouldContain($"/en/properties/{a.Id}");
        page.Html.ShouldNotContain("Own");
        page.Html.ShouldContain("action=\"/en/properties/agencies/cairo-homes\"");
        page.Canonical.ShouldBe("/agencies/cairo-homes");
        page.NoIndex.ShouldBeFalse();

        foreach (var path in new[] { "agencies/off-agency", "agencies/other-tenant", "agencies/nobody", "agencies/Cairo-Homes", "agencies/cairo-homes/x", "agencies/%27" })
            (await Handler(context).Handle(new("en", "/en/properties", path, 1, null), Ct)).Status.ShouldBe(Ardalis.Result.ResultStatus.NotFound);
    }

    [Fact]
    public async Task ASwitchedOffAgencyHasNoPageAndItsListingsShowNoLine()
    {
        var agency = await AgencyAsync("cairo-homes", "ا", "Cairo Homes");
        var listing = await ListingAsync("A", "agency:cairo-homes");
        await using (var context = _database.For("acme"))
        {
            var repo = new EfRepository<PortalAgency>(context);
            var stored = (await repo.FirstOrDefaultAsync(new Core.PortalAgencyAggregate.Specifications.PortalAgencyByIdSpec(agency.Id), Ct))!;
            stored.Disable(Now);
            await repo.UpdateAsync(stored, Ct);
        }

        await using var read = _database.For("acme");
        (await Handler(read).Handle(new("en", "/en/properties", "agencies/cairo-homes", 1, null), Ct)).Status.ShouldBe(Ardalis.Result.ResultStatus.NotFound);
        var detail = (await Handler(read).Handle(new("en", "/en/properties", listing.Id.ToString(), 1, null), Ct)).Value;
        detail.Html.ShouldNotContain("Listed by");
    }

    [Fact]
    public async Task TheFeedAndTheStaffFilterKnowTheSource()
    {
        await AgencyAsync("cairo-homes", "ا", "Cairo Homes");
        var a = await ListingAsync("A", "agency:cairo-homes");
        var own = await ListingAsync("Own", null);

        await using var read = _database.For("acme");
        var feed = (await new GetPublicFeedHandler(new EfRepository<Listing>(read), new EfRepository<PortalAgency>(read)).Handle(new(1, 50, "en"), Ct)).Value;
        feed.Items.Single(e => e.Id == a.Id).ListedBy.ShouldBe("Cairo Homes");
        feed.Items.Single(e => e.Id == own.Id).ListedBy.ShouldBeNull();
        var entry = (await new GetPublicEntryHandler(new EfRepository<Listing>(read), new EfRepository<PortalAgency>(read)).Handle(new(a.Id, "ar"), Ct)).Value;
        entry.ListedBy.ShouldBe("ا");

        var staff = await new EfRepository<Listing>(read).ListAsync(new ListingsPageSpec(new ListingFilter(SourceName: "agency:cairo-homes"), 1, 20), Ct);
        staff.Select(l => l.Id).ShouldBe([a.Id]);
    }
}
