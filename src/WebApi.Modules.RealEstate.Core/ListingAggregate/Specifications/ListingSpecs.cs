namespace soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;

/// <summary>One listing with its price history, tracked (for changing it).</summary>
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
        Query.Where(l => l.ListingKey == key && (l.Status == ListingStatus.Active || l.Status == ListingStatus.ComingSoon)).AsNoTracking();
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
    bool PublicOnly = false);

/// <summary>
/// One page of the listings that match the filter, newest first (by id: SQLite cannot order by DateTimeOffset), untracked. <c>CountAsync</c> with
/// the same specification ignores the paging, so it gives the total. Text is lowered on both sides, so it works the
/// same on every database engine.
/// </summary>
public sealed class ListingsPageSpec : Specification<Listing>
{
    public ListingsPageSpec(ListingFilter filter, int page, int pageSize)
    {
        var q = Query;
        // The public site shows only what is on the market (Active, Coming Soon), whatever else is asked for.
        if (filter.PublicOnly) q.Where(l => l.Status == ListingStatus.Active || l.Status == ListingStatus.ComingSoon);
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
