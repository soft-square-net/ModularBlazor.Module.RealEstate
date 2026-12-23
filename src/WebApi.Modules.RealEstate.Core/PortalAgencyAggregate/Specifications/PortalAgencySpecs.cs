namespace soft.square.net.WebApi.Modules.RealEstate.Core.PortalAgencyAggregate.Specifications;

/// <summary>One agency by id, tracked (deleted ones too, so they can be restored).</summary>
public sealed class PortalAgencyByIdSpec : SingleResultSpecification<PortalAgency>
{
    public PortalAgencyByIdSpec(int id) => Query.Where(a => a.Id == id);
}

/// <summary>One agency by its short name, deleted ones included (a slug stays reserved).</summary>
public sealed class PortalAgencyBySlugSpec : SingleResultSpecification<PortalAgency>
{
    public PortalAgencyBySlugSpec(string slug) => Query.Where(a => a.Slug == slug);
}

/// <summary>The agencies for the page: the live ones, or the deleted ones.</summary>
public sealed class PortalAgenciesSpec : Specification<PortalAgency>
{
    public PortalAgenciesSpec(bool deleted)
    {
        if (deleted) Query.Where(a => a.DeletedAt != null); else Query.Where(a => a.DeletedAt == null);
        Query.OrderBy(a => a.Slug);
    }
}

/// <summary>The agencies the job reads now: switched on and not deleted.</summary>
public sealed class EnabledPortalAgenciesSpec : Specification<PortalAgency>
{
    public EnabledPortalAgenciesSpec() => Query.Where(a => a.Enabled && a.DeletedAt == null).OrderBy(a => a.Slug);
}

/// <summary>The agencies that are read and whose pictures are copied (phase P5).</summary>
public sealed class CopyingPortalAgenciesSpec : Specification<PortalAgency>
{
    public CopyingPortalAgenciesSpec() => Query.Where(a => a.Enabled && a.CopyPictures && a.DeletedAt == null).OrderBy(a => a.Slug);
}

/// <summary>The agencies whose copies are still being deleted (deleted agencies too).</summary>
public sealed class CopyCleanupPendingPortalAgenciesSpec : Specification<PortalAgency>
{
    public CopyCleanupPendingPortalAgenciesSpec() => Query.Where(a => a.CopyCleanupPending);
}

/// <summary>The agencies whose listings are still being taken down.</summary>
public sealed class TakeDownPendingPortalAgenciesSpec : Specification<PortalAgency>
{
    public TakeDownPendingPortalAgenciesSpec() => Query.Where(a => a.TakeDownPending);
}
