namespace soft.square.net.WebApi.Modules.RealEstate.Core.ImportAggregate.Specifications;

/// <summary>The row that ties a source's record to a local listing, tracked (to update it).</summary>
public sealed class ImportedBySourceKeySpec : SingleResultSpecification<ImportedListing>
{
    public ImportedBySourceKeySpec(string sourceName, string sourceKey) => Query.Where(r => r.SourceName == sourceName && r.SourceKey == sourceKey);
}

/// <summary>Where a source stands in this tenant, tracked.</summary>
public sealed class ImportStateBySourceSpec : SingleResultSpecification<ImportState>
{
    public ImportStateBySourceSpec(string sourceName) => Query.Where(s => s.SourceName == sourceName);
}

/// <summary>Every row of one source, tracked (a full pass compares them with what the source serves).</summary>
public sealed class ImportedBySourceSpec : Specification<ImportedListing>
{
    public ImportedBySourceSpec(string sourceName) => Query.Where(r => r.SourceName == sourceName);
}

/// <summary>The rows of one source whose listing is still on the market (not taken down), at most <c>take</c>, tracked.</summary>
public sealed class ImportedLiveBySourceSpec : Specification<ImportedListing>
{
    public ImportedLiveBySourceSpec(string sourceName, int take) => Query.Where(r => r.SourceName == sourceName && r.TakenDownAt == null).OrderBy(r => r.Id).Take(take);
}

/// <summary>The row of a listing that was imported (tracked: not changed by the reader), by the local listing's id.</summary>
public sealed class ImportedByListingSpec : SingleResultSpecification<ImportedListing>
{
    public ImportedByListingSpec(int listingId) => Query.Where(r => r.ListingId == listingId).AsNoTracking();
}
