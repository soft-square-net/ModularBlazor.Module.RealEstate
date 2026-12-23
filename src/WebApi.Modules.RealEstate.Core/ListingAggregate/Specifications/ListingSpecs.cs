using System.Linq.Expressions;

namespace soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;

/// <summary>One listing with its price history, tracked (for changing it).</summary>
/// <summary>One listing by id, untracked and without its pictures or price history (for a title in a message).</summary>
public sealed class ListingHeadSpec : SingleResultSpecification<Listing>
{
    public ListingHeadSpec(int id) => Query.Where(l => l.Id == id).AsNoTracking();
}

public sealed class ListingByIdSpec : SingleResultSpecification<Listing>
{
    public ListingByIdSpec(int id) => Query.Where(l => l.Id == id).Include(l => l.PriceHistory).Include(l => l.Media);
}

/// <summary>One listing with its price history, untracked (for reading it).</summary>
public sealed class ListingReadByIdSpec : SingleResultSpecification<Listing>
{
    public ListingReadByIdSpec(int id) => Query.Where(l => l.Id == id).Include(l => l.PriceHistory).Include(l => l.Media).AsNoTracking();
}

/// <summary>A listing that is on the market (Active, Coming Soon), by its public key, untracked: what a visitor may write to.</summary>
public sealed class ListingOnMarketByKeySpec : SingleResultSpecification<Listing>
{
    public ListingOnMarketByKeySpec(Guid key) =>
        Query.Where(l => l.ListingKey == key && l.PortalHiddenAt == null && (l.Status == ListingStatus.Active || l.Status == ListingStatus.ComingSoon)).AsNoTracking();
}

/// <summary>What a list can be narrowed by. Every part is optional; <c>Text</c> matches title, city, address and description.</summary>
public sealed record ListingFilter(
    ListingStatus? Status = null,
    ListingPurpose? Purpose = null,
    string? City = null,
    string? PropertyType = null,
    decimal? MinPrice = null,
    decimal? MaxPrice = null,
    int? MinBedrooms = null,
    string? Text = null,
    int? LocationId = null,
    bool PublicOnly = false,
    string? SourceName = null);

/// <summary>
/// Whose listings a staff list may show when the caller's right is not tenant-wide: the caller's own, and those in a unit
/// the right was granted on (<paramref name="UnitIds"/>, 32-digit ids; a unit covers the units below it).
/// </summary>
public sealed record ListingVisibility(string Me, IReadOnlyList<string> UnitIds);

/// <summary>
/// One page of the listings that match the filter, newest first (by id: SQLite cannot order by DateTimeOffset), untracked. <c>CountAsync</c> with
/// the same specification ignores the paging, so it gives the total. Text is lowered on both sides, so it works the
/// same on every database engine.
/// </summary>
public sealed class ListingsPageSpec : Specification<Listing>
{
    private static Expression<Func<Listing, bool>> VisibleTo(ListingVisibility v)
    {
        var me = v.Me;
        var l = Expression.Parameter(typeof(Listing), "l");
        Expression body = Expression.Equal(Expression.Property(l, nameof(Listing.ListAgentKey)), Expression.Constant(me));
        var path = Expression.Property(l, nameof(Listing.UnitPath));
        var contains = typeof(string).GetMethod(nameof(string.Contains), [typeof(string)])!;
        foreach (var id in v.UnitIds.Where(id => id.Length == 32).Distinct())
        {
            // The listing's path holds the unit: the unit itself or one below it.
            var holds = Expression.AndAlso(Expression.NotEqual(path, Expression.Constant(null, typeof(string))),
                Expression.Call(path, contains, Expression.Constant("/" + id)));
            body = Expression.OrElse(body, holds);
        }
        return Expression.Lambda<Func<Listing, bool>>(body, l);
    }

    public ListingsPageSpec(ListingFilter filter, int page, int pageSize, ListingVisibility? visibility = null)
    {
        var q = Query;
        if (visibility is { } v) q.Where(VisibleTo(v));
        // The public site shows only what is on the market (Active, Coming Soon), whatever else is asked for.
        if (filter.PublicOnly) q.Where(l => l.PortalHiddenAt == null && (l.Status == ListingStatus.Active || l.Status == ListingStatus.ComingSoon));
        if (filter.Status is { } status) q.Where(l => l.Status == status);
        if (filter.Purpose is { } purpose) q.Where(l => l.Purpose == purpose);
        if (!string.IsNullOrWhiteSpace(filter.City))
        {
            var city = filter.City.Trim().ToLowerInvariant();
            q.Where(l => l.City != null && l.City.ToLower() == city);
        }
        if (!string.IsNullOrWhiteSpace(filter.PropertyType))
        {
            var type = filter.PropertyType.Trim().ToLowerInvariant();
            q.Where(l => l.PropertyType.ToLower() == type);
        }
        if (!string.IsNullOrWhiteSpace(filter.SourceName)) { var source = filter.SourceName.Trim(); q.Where(l => l.SourceName == source); }
        if (filter.LocationId is { } place) q.Where(l => l.LocationId == place);
        if (filter.MinPrice is { } min) q.Where(l => l.ListPrice >= min);
        if (filter.MaxPrice is { } max) q.Where(l => l.ListPrice <= max);
        if (filter.MinBedrooms is { } beds) q.Where(l => l.BedroomsTotal >= beds);
        if (!string.IsNullOrWhiteSpace(filter.Text))
        {
            var term = filter.Text.Trim().ToLowerInvariant();
            q.Where(l => l.Title.ToLower().Contains(term)
                || (l.City != null && l.City.ToLower().Contains(term))
                || (l.UnparsedAddress != null && l.UnparsedAddress.ToLower().Contains(term))
                || (l.PublicRemarks != null && l.PublicRemarks.ToLower().Contains(term)));
        }
        if (filter.PublicOnly) q.Include(l => l.Media); // the cover of each card
        // The public search shows promoted listings first (a flag the lifecycle job keeps), then the newest.
        if (filter.PublicOnly) q.OrderByDescending(l => l.IsFeatured).ThenByDescending(l => l.Id);
        else q.OrderByDescending(l => l.Id);
        q.Skip((page - 1) * pageSize).Take(pageSize)
            .AsNoTracking();
    }
}

/// <summary>
/// A page of the listings on the market in a steady order (by id, oldest first), so a reader that pages through them (the sitemap,
/// the search index) never skips or repeats one while promotions change. Untracked.
/// </summary>
public sealed class PublicFeedSpec : Specification<Listing>
{
    public PublicFeedSpec(int page, int pageSize) =>
        Query.Where(l => l.PortalHiddenAt == null && (l.Status == ListingStatus.Active || l.Status == ListingStatus.ComingSoon))
            .OrderBy(l => l.Id).Skip((page - 1) * pageSize).Take(pageSize).AsNoTracking();
}

/// <summary>
/// The listings on the market a RESO Web API request asks for: the caller's filter (already read and checked, see the use cases'
/// <c>ResoQueryReader</c>), their ordering and a window of rows, ending in the id so a page never repeats or skips a row. Untracked.
/// With <paramref name="paged"/> false (to count) there is no ordering, no paging and no media.
/// </summary>
public sealed class ResoPropertiesSpec : Specification<Listing>
{
    public ResoPropertiesSpec(System.Linq.Expressions.Expression<Func<Listing, bool>>? filter,
        IReadOnlyList<(System.Linq.Expressions.Expression<Func<Listing, object?>> Key, bool Descending)> order, int skip, int take, bool media, bool paged = true)
    {
        Query.Where(l => l.PortalHiddenAt == null && (l.Status == ListingStatus.Active || l.Status == ListingStatus.ComingSoon));
        if (filter is not null) Query.Where(filter);
        if (paged)
        {
            if (media) Query.Include(l => l.Media);
            IOrderedSpecificationBuilder<Listing>? ordered = null;
            foreach (var (key, descending) in order)
                ordered = ordered is null ? (descending ? Query.OrderByDescending(key) : Query.OrderBy(key)) : (descending ? ordered.ThenByDescending(key) : ordered.ThenBy(key));
            if (ordered is null) Query.OrderBy(l => l.Id); else ordered.ThenBy(l => l.Id);
            Query.Skip(skip).Take(take);
        }
        Query.AsNoTracking();
    }
}

/// <summary>One listing on the market by its public key (RESO <c>ListingKey</c>), with its media when asked. Untracked.</summary>
public sealed class ResoPropertyByKeySpec : SingleResultSpecification<Listing>
{
    public ResoPropertyByKeySpec(Guid key, bool media)
    {
        Query.Where(l => l.ListingKey == key && l.PortalHiddenAt == null && (l.Status == ListingStatus.Active || l.Status == ListingStatus.ComingSoon));
        if (media) Query.Include(l => l.Media);
        Query.AsNoTracking();
    }
}

/// <summary>The few listings a widget shows: on the market, optionally only promoted ones, narrowed by purpose, city and type, newest first, with their photos.</summary>
public sealed class PublicWidgetSpec : Specification<Listing>
{
    public PublicWidgetSpec(bool featuredOnly, ListingPurpose? purpose, string? city, string? propertyType, int limit)
    {
        var q = Query;
        q.Where(l => l.PortalHiddenAt == null && (l.Status == ListingStatus.Active || l.Status == ListingStatus.ComingSoon));
        if (featuredOnly) q.Where(l => l.IsFeatured);
        if (purpose is { } p) q.Where(l => l.Purpose == p);
        if (!string.IsNullOrWhiteSpace(city))
        {
            var c = city.Trim().ToLowerInvariant();
            q.Where(l => l.City != null && l.City.ToLower() == c);
        }
        if (!string.IsNullOrWhiteSpace(propertyType))
        {
            var t = propertyType.Trim().ToLowerInvariant();
            q.Where(l => l.PropertyType.ToLower() == t);
        }
        q.Include(l => l.Media).OrderByDescending(l => l.Id).Take(limit).AsNoTracking();
    }
}

/// <summary>The next <paramref name="take"/> listings that belong to a unit after id <paramref name="after"/>, by id, untracked (the one-off fill of the leads' unit paths).</summary>
public sealed class ListingsWithUnitAfterSpec : Specification<Listing>
{
    public ListingsWithUnitAfterSpec(int after, int take) => Query.Where(l => l.Id > after && l.UnitPath != null).OrderBy(l => l.Id).Take(take).AsNoTracking();
}

/// <summary>The listings in the unit at <paramref name="path"/> or below it, tracked (to rebase their paths when it moves).</summary>
public sealed class ListingsInUnitTreeSpec : Specification<Listing>
{
    public ListingsInUnitTreeSpec(string path)
    {
        var below = path + "/";
        Query.Where(l => l.UnitPath != null && (l.UnitPath == path || l.UnitPath.StartsWith(below)));
    }
}

/// <summary>
/// The listings time has something to do with: a hold that ended, an Active one past its expiration date, a promotion that ended.
/// Tracked, oldest first, at most <paramref name="max"/>; the job loops until none are left.
/// </summary>
public sealed class DueListingsSpec : Specification<Listing>
{
    public DueListingsSpec(DateTimeOffset now, int max) =>
        Query.Where(l => (l.Status == ListingStatus.Hold && l.HoldUntil != null && l.HoldUntil <= now)
                      || (l.Status == ListingStatus.Active && l.ExpirationDate != null && l.ExpirationDate <= now)
                      || (l.IsFeatured && l.FeaturedUntil != null && l.FeaturedUntil <= now))
            .OrderBy(l => l.Id).Take(max);
}

/// <summary>
/// What the portal compares to find possible duplicates: the on-market listings that came from agencies (hidden ones too, so staff can show them again),
/// at most <paramref name="max"/>, not tracked.
/// </summary>
public sealed class AgencyListingsOnMarketSpec : Specification<Listing>
{
    public AgencyListingsOnMarketSpec(int max) =>
        Query.Where(l => l.SourceName != null && l.SourceName.StartsWith("agency:") && (l.Status == ListingStatus.Active || l.Status == ListingStatus.ComingSoon))
            .OrderBy(l => l.Id).Take(max).AsNoTracking();
}
