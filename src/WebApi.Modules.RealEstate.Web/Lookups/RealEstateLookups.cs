using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Contracts.Lookups;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data;
using soft.square.net.WebApi.Modules.RealEstate.UseCases;

namespace soft.square.net.WebApi.Modules.RealEstate.Web.Lookups;

/// <summary>
/// The module's lookups (<c>GET /api/realestate/lookups/{name}</c>), over the current tenant's listings.
/// <list type="bullet">
/// <item><c>realestate.listings</c>: the listings on the public site (Active or Coming Soon, not hidden by the portal), newest
/// first, for a Dynamic Fields <c>Lookup</c> property such as the listing block of a post. Key = the listing id, text = its
/// title; searched on the title, the city and the id. Filters: purpose, property type and city. Needs
/// <see cref="RealEstatePermissions.Read"/>. Only public fields: no price, owner, agent or lead data.
/// <para>Search and queries list what is on the market. Resolving keys also answers a listing that left the market (sold,
/// expired, withdrawn, hidden), with its title marked as gone, so a stored pick never breaks; a draft or one in review is
/// never answered.</para></item>
/// </list>
/// </summary>
public sealed class RealEstateLookups : ILookupModule
{
    public const string Listings = "listings";

    /// <summary>The mark added to a listing that is not on the market any more, per culture.</summary>
    public const string GoneEn = " (not on the market)", GoneAr = " (غير معروض)";

    public void Register(ILookupBuilder lookups) =>
        lookups.For<ListingLookupRow>(Listings)
            .Label("Listings", "The listings on the public site, newest first.")
            .Permission(RealEstatePermissions.Read)
            .Key(r => r.Id)
            .Text(r => r.OnMarket ? r.Title : r.Title + GoneEn)
            .Text("ar", r => r.OnMarket ? r.Title : r.Title + GoneAr)
            .SearchOn(nameof(ListingLookupRow.Title), nameof(ListingLookupRow.City))
            .OrderBy(r => r.Id, descending: true)
            .FilterOn(nameof(ListingLookupRow.Purpose), "Purpose")
            .FilterOn(nameof(ListingLookupRow.PropertyType), "Type")
            .FilterOn(nameof(ListingLookupRow.City), "City")
            .Columns(nameof(ListingLookupRow.Id), nameof(ListingLookupRow.PropertyType), nameof(ListingLookupRow.City),
                nameof(ListingLookupRow.OnMarket))
            .FieldLabel(nameof(ListingLookupRow.Purpose), "ar", "الغرض")
            .FieldLabel(nameof(ListingLookupRow.PropertyType), "ar", "النوع")
            .FieldLabel(nameof(ListingLookupRow.City), "ar", "المدينة")
            .FieldLabel(nameof(ListingLookupRow.OnMarket), "en", "On the market")
            .FieldLabel(nameof(ListingLookupRow.OnMarket), "ar", "معروض الآن")
            .Source(services => ListingLookupRow.Query(
                services.GetRequiredService<RealEstateDbContext>(),
                ListsOnlyOnMarket(services.GetService<IHttpContextAccessor>()?.HttpContext?.Request.Path.Value)));

    /// <summary>
    /// Whether the request searches or queries <c>realestate.listings</c> (<c>GET .../lookups/listings</c>,
    /// <c>POST .../listings/query</c>): those list the market only. Anything else (<c>.../keys</c>, another module's in-process
    /// resolve) reads every listing that was on the market, so a stored pick still resolves.
    /// </summary>
    public static bool ListsOnlyOnMarket(string? path)
    {
        if (string.IsNullOrEmpty(path)) return false;
        var trimmed = path.TrimEnd('/');
        return trimmed.EndsWith("/lookups/" + Listings, StringComparison.OrdinalIgnoreCase)
               || trimmed.EndsWith("/lookups/" + Listings + "/query", StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>One row of <c>realestate.listings</c>: public fields only (the row type has no price, agent, owner or lead data).</summary>
public sealed class ListingLookupRow
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string Purpose { get; set; } = "";
    public string PropertyType { get; set; } = "";
    public string? City { get; set; }
    public bool OnMarket { get; set; }

    public static IQueryable<ListingLookupRow> Query(RealEstateDbContext db, bool onlyOnMarket)
    {
        var listings = db.Listings.AsNoTracking();
        listings = onlyOnMarket
            ? listings.Where(l => l.PortalHiddenAt == null && (l.Status == ListingStatus.Active || l.Status == ListingStatus.ComingSoon))
            : listings.Where(l => l.Status != ListingStatus.Draft && l.Status != ListingStatus.InReview);
        return listings.Select(l => new ListingLookupRow
        {
            Id = l.Id,
            Title = l.Title,
            Purpose = l.Purpose == ListingPurpose.ForRent ? "rent" : "sale",
            PropertyType = l.PropertyType,
            City = l.City,
            OnMarket = l.PortalHiddenAt == null && (l.Status == ListingStatus.Active || l.Status == ListingStatus.ComingSoon)
        });
    }
}
