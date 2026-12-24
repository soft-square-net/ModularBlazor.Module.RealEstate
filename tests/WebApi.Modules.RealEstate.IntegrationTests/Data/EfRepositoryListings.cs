using soft.square.net.WebApi.Modules.RealEstate.Core.PortalAgencyAggregate;
using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;

using Web = soft.square.net.WebApi.Modules.RealEstate.Web;

namespace soft.square.net.WebApi.Modules.RealEstate.IntegrationTests.Data;

/// <summary>The module's mapping and specifications through the platform's repository, on a real database.</summary>
public sealed class EfRepositoryListings : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 9, 0, 0, TimeSpan.Zero);
    private readonly RealEstateDatabase _database = new();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _database.Dispose();

    private static ListingDetails Details(string title = "شقة في التجمع", decimal price = 2_500_000m, string city = "القاهرة", int beds = 3,
        ListingPurpose purpose = ListingPurpose.ForSale, string remarks = "") =>
        new(title, purpose, "Residential", "Apartment", price, "EGP", BedroomsTotal: beds, LivingArea: 150m, Country: "EG", City: city,
            PublicRemarks: remarks, Latitude: 30.01m, Longitude: 31.43m);

    private async Task<Listing> AddAsync(ListingDetails details, string tenant = "acme", ListingStatus? status = null)
    {
        await using var context = _database.For(tenant);
        var listing = Listing.Create("agent-1", details, Now);
        if (status is { } to) listing.ChangeStatus(to, null, Now);
        return await new EfRepository<Listing>(context).AddAsync(listing, Ct);
    }

    [Fact]
    public async Task StoresAListingWithItsHistoryForItsTenantOnly()
    {
        var saved = await AddAsync(Details());

        await using (var acme = _database.For("acme"))
        {
            var listing = await new EfRepository<Listing>(acme).FirstOrDefaultAsync(new ListingReadByIdSpec(saved.Id), Ct);
            listing.ShouldNotBeNull();
            listing.TenantId.ShouldBe("acme");
            listing.Title.ShouldBe("شقة في التجمع");
            listing.ListPrice.ShouldBe(2_500_000m);
            listing.Latitude.ShouldBe(30.01m);
            listing.Status.ShouldBe(ListingStatus.Draft);
            listing.PriceHistory.Count.ShouldBe(1);
        }
        await using (var globex = _database.For("globex"))
            (await new EfRepository<Listing>(globex).GetByIdAsync(saved.Id, Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task APriceChangeAndAStatusChangeAreSavedAndTheVersionGuardsTheRow()
    {
        var saved = await AddAsync(Details());

        await using (var context = _database.For("acme"))
        {
            var repo = new EfRepository<Listing>(context);
            var listing = (await repo.FirstOrDefaultAsync(new ListingByIdSpec(saved.Id), Ct))!;
            listing.Edit(Details(price: 2_200_000m), "agent-2", Now.AddDays(1));
            listing.ChangeStatus(ListingStatus.Active, null, Now.AddDays(1));
            await repo.UpdateAsync(listing, Ct);
        }

        await using var check = _database.For("acme");
        var stored = (await new EfRepository<Listing>(check).FirstOrDefaultAsync(new ListingReadByIdSpec(saved.Id), Ct))!;
        stored.Status.ShouldBe(ListingStatus.Active);
        stored.ListPrice.ShouldBe(2_200_000m);
        stored.OriginalListPrice.ShouldBe(2_500_000m);
        stored.Version.ShouldBe(2);
        stored.PriceHistory.Select(c => c.NewPrice).ShouldBe([2_500_000m, 2_200_000m]);
    }

    [Fact]
    public async Task DeletingADraftDeletesItsHistory()
    {
        var saved = await AddAsync(Details());

        await using (var context = _database.For("acme"))
        {
            var repo = new EfRepository<Listing>(context);
            await repo.DeleteAsync((await repo.FirstOrDefaultAsync(new ListingByIdSpec(saved.Id), Ct))!, Ct);
        }

        await using var check = _database.For("acme");
        (await new EfRepository<Listing>(check).GetByIdAsync(saved.Id, Ct)).ShouldBeNull();
        (await check.Set<PriceChange>().CountAsync(Ct)).ShouldBe(0);
    }

    [Fact]
    public async Task FiltersByStatusPurposePriceBedroomsAndCity()
    {
        await AddAsync(Details("A", 1_000_000m, "القاهرة", 2), status: ListingStatus.Active);
        await AddAsync(Details("B", 3_000_000m, "القاهرة", 4), status: ListingStatus.Active);
        await AddAsync(Details("C", 3_000_000m, "الإسكندرية", 4, ListingPurpose.ForRent), status: ListingStatus.Active);
        await AddAsync(Details("D", 3_000_000m, "القاهرة", 4)); // a draft
        await AddAsync(Details("E", 3_000_000m, "القاهرة", 4), tenant: "globex", status: ListingStatus.Active);

        await using var context = _database.For("acme");
        var repo = new EfRepository<Listing>(context);

        async Task<string[]> Titles(ListingFilter filter) =>
            [.. (await repo.ListAsync(new ListingsPageSpec(filter, 1, 20), Ct)).Select(l => l.Title).Order()];

        (await Titles(new ListingFilter(Status: ListingStatus.Active))).ShouldBe(["A", "B", "C"]);
        (await Titles(new ListingFilter(Status: ListingStatus.Active, City: "القاهرة"))).ShouldBe(["A", "B"]);
        (await Titles(new ListingFilter(Purpose: ListingPurpose.ForRent))).ShouldBe(["C"]);
        (await Titles(new ListingFilter(MinPrice: 2_000_000m, MaxPrice: 3_500_000m, Status: ListingStatus.Active))).ShouldBe(["B", "C"]);
        (await Titles(new ListingFilter(MinBedrooms: 3, Status: ListingStatus.Active))).ShouldBe(["B", "C"]);
        (await Titles(new ListingFilter(PropertyType: "residential", Status: ListingStatus.Draft))).ShouldBe(["D"]);
    }

    [Fact]
    public async Task SearchesTheTextIgnoringCaseAndPagesAndCountsAll()
    {
        for (var i = 1; i <= 5; i++) await AddAsync(Details($"Villa {i}", remarks: i == 5 ? "Garden and POOL" : ""));
        await AddAsync(Details("Flat"));

        await using var context = _database.For("acme");
        var repo = new EfRepository<Listing>(context);

        var paged = new ListingsPageSpec(new ListingFilter(Text: "villa"), page: 2, pageSize: 2);
        (await repo.ListAsync(paged, Ct)).Count.ShouldBe(2);
        (await repo.CountAsync(paged, Ct)).ShouldBe(5);

        var byRemark = await repo.ListAsync(new ListingsPageSpec(new ListingFilter(Text: "pool"), 1, 20), Ct);
        byRemark.Select(l => l.Title).ShouldBe(["Villa 5"]);
    }
    [Fact]
    public async Task TheVisibilityFilterRunsInTheDatabaseAndTheUnitIsStored()
    {
        var branch = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var team = Guid.Parse("22222222-2222-2222-2222-222222222222");
        var other = Guid.Parse("33333333-3333-3333-3333-333333333333");
        var inTeam = await AddAsync(Details(title: "في الفريق"));
        var elsewhere = await AddAsync(Details(title: "في وحدة أخرى"));
        var unplaced = await AddAsync(Details(title: "بلا وحدة"));
        await using (var context = _database.For("acme"))
        {
            var repo = new EfRepository<Listing>(context);
            var a = (await repo.FirstOrDefaultAsync(new ListingByIdSpec(inTeam.Id), Ct))!;
            a.SetUnit(team, $"/{UnitPathRules.Id(branch)}/{UnitPathRules.Id(team)}", Now);
            await repo.UpdateAsync(a, Ct);
            var b = (await repo.FirstOrDefaultAsync(new ListingByIdSpec(elsewhere.Id), Ct))!;
            b.SetUnit(other, "/" + UnitPathRules.Id(other), Now);
            await repo.UpdateAsync(b, Ct);
        }

        await using var read = _database.For("acme");
        var reader = new EfRepository<Listing>(read);
        var stored = (await reader.FirstOrDefaultAsync(new ListingReadByIdSpec(inTeam.Id), Ct))!;
        stored.UnitId.ShouldBe(team);
        stored.Scopes.Count.ShouldBe(2);

        var byBranch = await reader.ListAsync(new ListingsPageSpec(new ListingFilter(), 1, 20, new ListingVisibility("manager", [UnitPathRules.Id(branch)])), Ct);
        byBranch.Select(l => l.Id).ShouldBe([inTeam.Id]);
        var asOwner = await reader.ListAsync(new ListingsPageSpec(new ListingFilter(), 1, 20, new ListingVisibility("agent-1", [])), Ct);
        asOwner.Count.ShouldBe(3); // all three were written by agent-1
        var nobody = await reader.ListAsync(new ListingsPageSpec(new ListingFilter(), 1, 20, new ListingVisibility("someone", [])), Ct);
        nobody.ShouldBeEmpty();
        unplaced.Id.ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task ListingsUnderAMovedUnitAreFoundAndRebasedAndTheNewPathIsStored()
    {
        var branch = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var team = Guid.Parse("22222222-2222-2222-2222-222222222222");
        var sibling = Guid.Parse("11111111-1111-1111-1111-111111111112");
        var parent = Guid.Parse("33333333-3333-3333-3333-333333333333");
        var oldBranch = "/" + UnitPathRules.Id(branch);
        var newBranch = "/" + UnitPathRules.Id(parent) + oldBranch;
        var a = await AddAsync(Details(title: "في الفرع"));
        var b = await AddAsync(Details(title: "في الفريق"));
        var c = await AddAsync(Details(title: "وحدة مجاورة"));
        await AddAsync(Details(title: "بلا وحدة"));
        await using (var context = _database.For("acme"))
        {
            var repo = new EfRepository<Listing>(context);
            foreach (var (id, unit, path) in new[] { (a.Id, branch, oldBranch), (b.Id, team, oldBranch + "/" + UnitPathRules.Id(team)), (c.Id, sibling, "/" + UnitPathRules.Id(sibling)) })
            {
                var listing = (await repo.FirstOrDefaultAsync(new ListingByIdSpec(id), Ct))!;
                listing.SetUnit(unit, path, Now);
                await repo.UpdateAsync(listing, Ct);
            }
        }

        await using (var context = _database.For("acme"))
        {
            var repo = new EfRepository<Listing>(context);
            var found = await repo.ListAsync(new ListingsInUnitTreeSpec(oldBranch), Ct);
            found.Select(l => l.Id).ShouldBe([a.Id, b.Id], ignoreOrder: true); // the neighbour with the same prefix is not below the branch
            foreach (var listing in found) listing.RebaseUnit(oldBranch, newBranch).ShouldBeTrue();
            await context.SaveChangesAsync(Ct);
        }

        await using var read = _database.For("acme");
        var stored = await new EfRepository<Listing>(read).FirstOrDefaultAsync(new ListingReadByIdSpec(b.Id), Ct);
        stored!.UnitPath.ShouldBe(newBranch + "/" + UnitPathRules.Id(team));
    }

    [Fact]
    public async Task APromotedListingComesFirstInThePublicSearchAndThePromotionIsStored()
    {
        var older = await AddAsync(Details(title: "الأقدم"), status: ListingStatus.Active);
        var newer = await AddAsync(Details(title: "الأحدث"), status: ListingStatus.Active);
        await using (var context = _database.For("acme"))
        {
            var repo = new EfRepository<Listing>(context);
            var listing = (await repo.FirstOrDefaultAsync(new ListingByIdSpec(older.Id), Ct))!;
            listing.Feature(Now.AddDays(5), sponsored: true, Now);
            await repo.UpdateAsync(listing, Ct);
        }

        await using var read = _database.For("acme");
        var repo2 = new EfRepository<Listing>(read);
        var page = await repo2.ListAsync(new ListingsPageSpec(new ListingFilter(PublicOnly: true), 1, 20), Ct);
        page.Select(l => l.Id).ShouldBe([older.Id, newer.Id]); // the older one is promoted, so it is first
        page[0].IsSponsored.ShouldBeTrue();
        page[0].FeaturedUntil.ShouldBe(Now.AddDays(5));

        var admin = await repo2.ListAsync(new ListingsPageSpec(new ListingFilter(), 1, 20), Ct);
        admin.Select(l => l.Id).ShouldBe([newer.Id, older.Id]); // the staff list keeps newest first
    }

    [Fact]
    public async Task ThePublicSearchShowsOnlyWhatIsOnTheMarketForItsTenant()
    {
        var active = await AddAsync(Details(title: "شقة معروضة"), status: ListingStatus.Active);
        var draft = await AddAsync(Details(title: "مسودة"));
        await AddAsync(Details(title: "شقة أخرى"), tenant: "globex", status: ListingStatus.Active);

        await using var context = _database.For("acme");
        var handler = new soft.square.net.WebApi.Modules.RealEstate.UseCases.Public.GetPublicPageHandler(new EfRepository<Listing>(context), new EfRepository<PortalAgency>(context));

        var search = await handler.Handle(new("ar", "/ar/properties", "", 1, "min=%D9%A1&beds=2"), Ct);
        search.IsSuccess.ShouldBeTrue();
        search.Value.Html.ShouldContain($"/ar/properties/{active.Id}");
        search.Value.Html.ShouldNotContain($"/ar/properties/{draft.Id}");
        search.Value.NoIndex.ShouldBeTrue(); // a filtered search is not indexed

        (await handler.Handle(new("ar", "/ar/properties", active.Id.ToString(), 1, null), Ct)).IsSuccess.ShouldBeTrue();
        (await handler.Handle(new("ar", "/ar/properties", draft.Id.ToString(), 1, null), Ct)).Status.ShouldBe(Ardalis.Result.ResultStatus.NotFound);
        (await handler.Handle(new("ar", "/ar/properties", "abc", 1, null), Ct)).Status.ShouldBe(Ardalis.Result.ResultStatus.NotFound);
        (await handler.Handle(new("ar", "/ar/properties", "", 9, null), Ct)).Status.ShouldBe(Ardalis.Result.ResultStatus.NotFound); // past the last page
    }

    [Fact]
    public async Task MediaIsSavedReplacedAndShownAsTheCoverInThePublicSearch()
    {
        var saved = await AddAsync(Details(title: "شقة بصور"), status: ListingStatus.Active);

        await using (var context = _database.For("acme"))
        {
            var repo = new EfRepository<Listing>(context);
            var listing = (await repo.FirstOrDefaultAsync(new ListingByIdSpec(saved.Id), Ct))!;
            listing.SetMedia([new(MediaKind.Photo, "https://cdn.example/old.jpg"), new(MediaKind.Brochure, "https://cdn.example/b.pdf")], Now);
            await repo.UpdateAsync(listing, Ct);
        }
        await using (var context = _database.For("acme"))
        {
            var repo = new EfRepository<Listing>(context);
            var listing = (await repo.FirstOrDefaultAsync(new ListingByIdSpec(saved.Id), Ct))!;
            listing.SetMedia([new(MediaKind.Photo, "https://cdn.example/new.jpg", "f9", "Front")], Now);
            await repo.UpdateAsync(listing, Ct);
        }

        await using var check = _database.For("acme");
        var stored = (await new EfRepository<Listing>(check).FirstOrDefaultAsync(new ListingReadByIdSpec(saved.Id), Ct))!;
        stored.Media.Select(m => (m.Url, m.AssetId, m.Caption)).ShouldBe([("https://cdn.example/new.jpg", "f9", "Front")]);
        (await check.Set<ListingMedia>().CountAsync(Ct)).ShouldBe(1); // the replaced rows are gone

        var handler = new soft.square.net.WebApi.Modules.RealEstate.UseCases.Public.GetPublicPageHandler(new EfRepository<Listing>(check), new EfRepository<PortalAgency>(check));
        var search = await handler.Handle(new("en", "/en/properties", "", 1, null), Ct);
        search.Value.Html.ShouldContain("class=\"re-cover\"");
        search.Value.Html.ShouldContain("https://cdn.example/new.jpg");
    }

    [Fact]
    public async Task TheListingsLookupSearchesTheMarketAndStillResolvesWhatLeftIt()
    {
        var active = await AddAsync(Details(title: "Active one", city: "Giza"), status: ListingStatus.Active);
        var soon = await AddAsync(Details(title: "Soon one"), status: ListingStatus.ComingSoon);
        var sold = await AddAsync(Details(title: "Sold one"), status: ListingStatus.Active);
        var draft = await AddAsync(Details(title: "Draft one"));
        Listing hidden;
        await using (var context = _database.For("acme"))
            hidden = await new EfRepository<Listing>(context).AddAsync(
                Listing.Import("agent-1", Details(title: "Hidden one"), ListingStatus.Active, Now, sourceName: "Partner"), Ct);
        await AddAsync(Details(title: "Other tenant"), tenant: "globex", status: ListingStatus.Active);
        await using (var context = _database.For("acme"))
        {
            var repo = new EfRepository<Listing>(context);
            var listing = (await repo.FirstOrDefaultAsync(new ListingByIdSpec(hidden.Id), Ct))!;
            listing.SetPortalHidden(true, null, Now);
            await repo.UpdateAsync(listing, Ct);
            var closing = (await repo.FirstOrDefaultAsync(new ListingByIdSpec(sold.Id), Ct))!;
            closing.ChangeStatus(ListingStatus.Closed, 1_000_000m, Now);
            await repo.UpdateAsync(closing, Ct);
        }

        await using var read = _database.For("acme");
        var db = read;
        // search and query: the market only
        (await Web.Lookups.ListingLookupRow.Query(db, onlyOnMarket: true).Select(r => r.Id).ToListAsync(Ct))
            .Order().ShouldBe([active.Id, soon.Id]);
        // resolving keys: also what left the market, marked, but never a draft
        var keys = await Web.Lookups.ListingLookupRow.Query(db, onlyOnMarket: false).ToListAsync(Ct);
        keys.Select(r => r.Id).Order().ShouldBe([active.Id, soon.Id, sold.Id, hidden.Id]);
        keys.Single(r => r.Id == sold.Id).OnMarket.ShouldBeFalse();
        keys.Single(r => r.Id == hidden.Id).OnMarket.ShouldBeFalse();
        keys.Single(r => r.Id == active.Id).OnMarket.ShouldBeTrue();
        keys.Single(r => r.Id == active.Id).City.ShouldBe("Giza");
        keys.Select(r => r.Id).ShouldNotContain(draft.Id);

        Web.Lookups.RealEstateLookups.ListsOnlyOnMarket("/api/realestate/lookups/listings").ShouldBeTrue();
        Web.Lookups.RealEstateLookups.ListsOnlyOnMarket("/api/realestate/lookups/listings/query/").ShouldBeTrue();
        Web.Lookups.RealEstateLookups.ListsOnlyOnMarket("/api/realestate/lookups/listings/keys").ShouldBeFalse();
        Web.Lookups.RealEstateLookups.ListsOnlyOnMarket(null).ShouldBeFalse();
    }

    [Fact]
    public async Task TheFeedAndTheWidgetsShowOnlyWhatIsOnTheMarketForTheirTenant()
    {
        var first = await AddAsync(Details(title: "الأول", remarks: "وصف عام"), status: ListingStatus.Active);
        var second = await AddAsync(Details(title: "Second", city: "Giza", purpose: ListingPurpose.ForRent), status: ListingStatus.ComingSoon);
        var draft = await AddAsync(Details(title: "Draft"));
        var other = await AddAsync(Details(title: "Other tenant"), tenant: "globex", status: ListingStatus.Active);
        await using (var context = _database.For("acme"))
        {
            var repo = new EfRepository<Listing>(context);
            var listing = (await repo.FirstOrDefaultAsync(new ListingByIdSpec(first.Id), Ct))!;
            listing.Feature(Now.AddDays(5), sponsored: false, Now);
            await repo.UpdateAsync(listing, Ct);
        }

        await using var read = _database.For("acme");
        var repo2 = new EfRepository<Listing>(read);
        var feed = await new UseCases.Public.GetPublicFeedHandler(repo2, new EfRepository<PortalAgency>(read)).Handle(new(1, 1, "en"), Ct);
        feed.Value.Total.ShouldBe(2);
        feed.Value.Items.Select(e => e.Id).ShouldBe([first.Id]); // oldest first, one a page
        feed.Value.Items[0].Text.ShouldBe("وصف عام");
        var next = await new UseCases.Public.GetPublicFeedHandler(repo2, new EfRepository<PortalAgency>(read)).Handle(new(2, 1, "en"), Ct);
        next.Value.Items.Select(e => e.Id).ShouldBe([second.Id]);

        var entry = new UseCases.Public.GetPublicEntryHandler(repo2, new EfRepository<PortalAgency>(read));
        (await entry.Handle(new(second.Id, "en"), Ct)).IsSuccess.ShouldBeTrue();
        (await entry.Handle(new(draft.Id, "en"), Ct)).Status.ShouldBe(Ardalis.Result.ResultStatus.NotFound);

        var widget = new UseCases.Public.GetPublicWidgetHandler(repo2, new EfRepository<PortalAgency>(read));
        var featured = await widget.Handle(new("featured", "ar", "/ar/properties", 4, null, null, null), Ct);
        featured.Value.Html.ShouldContain($"/ar/properties/{first.Id}");
        featured.Value.Html.ShouldNotContain($"/ar/properties/{second.Id}");
        var rent = await widget.Handle(new("latest", "en", "/en/properties", 4, "rent", "giza", null), Ct);
        rent.Value.Html.ShouldContain($"/en/properties/{second.Id}");
        rent.Value.Html.ShouldNotContain($"/en/properties/{first.Id}");
        (await widget.Handle(new("latest", "en", null, 4, null, "Nowhere", null), Ct)).Value.Html.ShouldBe("");
        (await widget.Handle(new("script", "en", null, 4, null, null, null), Ct)).Status.ShouldBe(Ardalis.Result.ResultStatus.NotFound);

        // One listing's card for a post: on the market only, this tenant only, a level-3 title, and the price can be left out.
        var card = new UseCases.Public.GetPublicListingCardHandler(repo2, new EfRepository<PortalAgency>(read));
        var shown = await card.Handle(new(first.Id, "ar", "/ar/properties"), Ct);
        shown.Value.Id.ShouldBe(first.Id);
        shown.Value.Title.ShouldBe("الأول");
        shown.Value.Html.ShouldContain($"<h3><a href=\"/ar/properties/{first.Id}\">الأول</a></h3>");
        shown.Value.Html.ShouldNotContain("<h2");
        var priced = (await card.Handle(new(second.Id, "en", "/en/properties"), Ct)).Value.Html;
        var unpriced = (await card.Handle(new(second.Id, "en", "/en/properties", ShowPrice: false), Ct)).Value.Html;
        priced.ShouldContain("EGP");
        unpriced.ShouldNotContain("EGP");
        unpriced.ShouldContain("Giza"); // the rest of the line stays
        (await card.Handle(new(draft.Id, "en", null), Ct)).Status.ShouldBe(Ardalis.Result.ResultStatus.NotFound);
        (await card.Handle(new(other.Id, "en", null), Ct)).Status.ShouldBe(Ardalis.Result.ResultStatus.NotFound);
        (await card.Handle(new(999999, "en", null), Ct)).Status.ShouldBe(Ardalis.Result.ResultStatus.NotFound);
    }
}
