using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;

namespace soft.square.net.WebApi.Modules.RealEstate.Core.OpenHouseAggregate.Specifications;

/// <summary>A listing's events, soonest first, untracked.</summary>
public sealed class OpenHousesOfListingSpec : Specification<OpenHouse>
{
    public OpenHousesOfListingSpec(int listingId) => Query.Where(o => o.ListingId == listingId).OrderBy(o => o.StartsAt).ThenBy(o => o.Id).AsNoTracking();
}

/// <summary>One event of a listing, tracked (to delete it).</summary>
public sealed class OpenHouseOfListingSpec : SingleResultSpecification<OpenHouse>
{
    public OpenHouseOfListingSpec(int listingId, int id) => Query.Where(o => o.ListingId == listingId && o.Id == id);
}

/// <summary>
/// What the public feed shows: events not over yet, of listings that are on the market (Active, Coming Soon), in the order of their ids
/// (stable while events come and go), with the listing loaded for its public key. <c>paged</c> false is for counting.
/// </summary>
public sealed class ResoOpenHousesSpec : Specification<OpenHouse>
{
    public ResoOpenHousesSpec(DateTimeOffset now, int skip, int take, bool paged = true)
    {
        Query.Where(o => o.EndsAt > now && o.Listing != null && (o.Listing.Status == ListingStatus.Active || o.Listing.Status == ListingStatus.ComingSoon));
        if (paged) Query.Include(o => o.Listing).OrderBy(o => o.Id).Skip(skip).Take(take);
        Query.AsNoTracking();
    }
}

/// <summary>One public event by its key (same rules as the list).</summary>
public sealed class ResoOpenHouseByKeySpec : SingleResultSpecification<OpenHouse>
{
    public ResoOpenHouseByKeySpec(Guid key, DateTimeOffset now) =>
        Query.Where(o => o.OpenHouseKey == key && o.EndsAt > now && o.Listing != null && (o.Listing.Status == ListingStatus.Active || o.Listing.Status == ListingStatus.ComingSoon))
            .Include(o => o.Listing).AsNoTracking();
}
