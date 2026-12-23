namespace soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;

/// <summary>Live listings of a source that still have a photo to copy (tracked: the copy changes them).</summary>
public sealed class ListingsWithPicturesToCopySpec : Specification<Listing>
{
    public ListingsWithPicturesToCopySpec(string sourceName, int take) =>
        Query.Where(l => l.SourceName == sourceName && l.Status != ListingStatus.Expired && l.Status != ListingStatus.Closed && l.Status != ListingStatus.Canceled
                && l.Status != ListingStatus.Withdrawn
                && l.Media.Any(m => m.Kind == MediaKind.Photo && m.SourceUrl == null && m.AssetId == null && m.CopyTries < ListingMedia.MaxCopyTries && m.Url.StartsWith("https://")))
            .OrderBy(l => l.Id).Include(l => l.Media).Take(take);
}

/// <summary>Listings of a source that hold at least one copy (tracked), for withdrawing them.</summary>
public sealed class ListingsWithCopiesSpec : Specification<Listing>
{
    public ListingsWithCopiesSpec(string sourceName, int take) =>
        Query.Where(l => l.SourceName == sourceName && l.Media.Any(m => m.SourceUrl != null)).OrderBy(l => l.Id).Include(l => l.Media).Take(take);
}

/// <summary>A listing that still uses this Storage file (read only): none means the file can go.</summary>
public sealed class ListingUsingAssetSpec : Specification<Listing>
{
    public ListingUsingAssetSpec(string assetId) => Query.Where(l => l.Media.Any(m => m.AssetId == assetId)).Take(1).AsNoTracking();
}

/// <summary>A listing that holds a copy with this content hash (read only, with its media): the file is reused instead of stored again.</summary>
public sealed class ListingWithCopyHashSpec : Specification<Listing>
{
    public ListingWithCopyHashSpec(string hash) =>
        Query.Where(l => l.Media.Any(m => m.ContentHash == hash && m.AssetId != null)).Include(l => l.Media).Take(1).AsNoTracking();
}
