namespace soft.square.net.WebApi.Modules.RealEstate.Core.LocationAggregate.Specifications;

public sealed class LocationByIdSpec : SingleResultSpecification<Location>
{
    public LocationByIdSpec(int id) => Query.Where(l => l.Id == id);
}

public sealed class LocationByCodeSpec : SingleResultSpecification<Location>
{
    public LocationByCodeSpec(string code) => Query.Where(l => l.Code == code);
}

/// <summary>The places in tree order for a list: by kind, then English name. The whole tree is small (a few thousand rows at most).</summary>
public sealed class LocationsSpec : Specification<Location>
{
    public LocationsSpec(int? parentId = null) =>
        Query.Where(l => parentId == null || l.ParentId == parentId).OrderBy(l => l.Kind).ThenBy(l => l.NameEn).AsNoTracking();
}

public sealed class LocationChildrenSpec : Specification<Location>
{
    public LocationChildrenSpec(int parentId) => Query.Where(l => l.ParentId == parentId);
}
