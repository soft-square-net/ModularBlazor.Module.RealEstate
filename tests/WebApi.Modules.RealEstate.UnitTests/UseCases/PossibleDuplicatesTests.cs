using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.UnitTests.Core;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Portal;

namespace soft.square.net.WebApi.Modules.RealEstate.UnitTests.UseCases;

public sealed class PossibleDuplicatesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);
    private static int _id;

    private static Listing From(string agency, decimal area = 120, decimal price = 2_000_000, string city = "Cairo", string type = "Apartment", decimal? lat = null, decimal? lon = null,
        ListingPurpose purpose = ListingPurpose.ForSale, string currency = "EGP")
    {
        var d = ListingRules.Details() with { LivingArea = area, ListPrice = price, City = city, PropertyType = type, Latitude = lat, Longitude = lon, Purpose = purpose, Currency = currency };
        var l = Listing.Import("bot", d, ListingStatus.Active, Now, null, "agency:" + agency);
        typeof(Listing).GetProperty(nameof(Listing.Id))!.SetValue(l, ++_id);
        return l;
    }

    [Fact]
    public void Two_agencies_listing_a_similar_flat_form_a_group_and_a_third_is_chained_in()
    {
        var a = From("cairo-homes");
        var b = From("nile-estates", area: 122, price: 2_080_000);
        var c = From("delta-realty", area: 124, price: 2_150_000);   // close to b, not within 3% of a: chained through b

        var groups = DuplicateFinder.Find([a, b, c]);

        groups.Count.ShouldBe(1);
        groups[0].Items.Select(i => i.Agency).ShouldBe(["cairo-homes", "nile-estates", "delta-realty"]);
    }

    [Theory]
    [InlineData(130, 2_000_000, "Cairo", "Apartment")]      // area off by more than 3%
    [InlineData(120, 2_200_000, "Cairo", "Apartment")]      // price off by more than 5%
    [InlineData(120, 2_000_000, "Giza", "Apartment")]       // another city
    [InlineData(120, 2_000_000, "Cairo", "Villa")]          // another type
    public void A_listing_that_differs_in_a_compared_field_is_not_a_duplicate(decimal area, decimal price, string city, string type) =>
        DuplicateFinder.Find([From("cairo-homes"), From("nile-estates", area, price, city, type)]).ShouldBeEmpty();

    [Fact]
    public void The_city_is_compared_without_case_but_purpose_and_currency_must_match()
    {
        DuplicateFinder.Find([From("a1"), From("b1", city: "CAIRO ")]).Count.ShouldBe(1);
        DuplicateFinder.Find([From("a2"), From("b2", purpose: ListingPurpose.ForRent)]).ShouldBeEmpty();
        DuplicateFinder.Find([From("a3"), From("b3", currency: "USD")]).ShouldBeEmpty();
    }

    [Fact]
    public void The_same_agencys_own_listings_are_never_each_others_duplicates() =>
        DuplicateFinder.Find([From("cairo-homes"), From("cairo-homes")]).ShouldBeEmpty();

    [Fact]
    public void With_coordinates_on_both_they_must_be_within_100_metres()
    {
        DuplicateFinder.Find([From("a1", lat: 30.0300m, lon: 31.4700m), From("b1", lat: 30.0305m, lon: 31.4700m)]).Count.ShouldBe(1);   // about 55 m
        DuplicateFinder.Find([From("a2", lat: 30.0300m, lon: 31.4700m), From("b2", lat: 30.0320m, lon: 31.4700m)]).ShouldBeEmpty();     // about 220 m
        DuplicateFinder.Find([From("a3", lat: 30.0300m, lon: 31.4700m), From("b3")]).Count.ShouldBe(1);                                  // one has none: not used
    }

    [Fact]
    public void Haversine_gives_about_111_km_for_a_degree_of_latitude() =>
        DuplicateFinder.Metres(30, 31, 31, 31).ShouldBe(111_195, 200);

    [Fact]
    public void A_listing_without_area_or_price_is_never_matched()
    {
        var noArea = From("a"); typeof(Listing).GetProperty(nameof(Listing.LivingArea))!.SetValue(noArea, null);
        DuplicateFinder.Find([noArea, From("b")]).ShouldBeEmpty();
    }

    [Fact]
    public void Hiding_is_for_imported_listings_only_keeps_a_note_and_is_idempotent()
    {
        var l = From("cairo-homes");
        l.SetPortalHidden(true, "  duplicate  ", Now).ShouldBeTrue();
        (l.PortalHiddenAt, l.PortalHiddenNote).ShouldBe((Now, "duplicate"));
        l.SetPortalHidden(true, "duplicate", Now.AddHours(1)).ShouldBeFalse();
        l.SetPortalHidden(false, null, Now.AddHours(2)).ShouldBeTrue();
        (l.PortalHiddenAt, l.PortalHiddenNote).ShouldBe((null, null));
        Should.Throw<DomainException>(() => l.SetPortalHidden(true, new string('x', 201), Now));

        var local = Listing.Create("agent", ListingRules.Details(), Now);
        Should.Throw<DomainException>(() => local.SetPortalHidden(true, null, Now));
    }
}
