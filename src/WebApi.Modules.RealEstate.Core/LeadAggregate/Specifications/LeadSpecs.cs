namespace soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate.Specifications;

/// <summary>One lead, tracked (for changing or deleting it).</summary>
public sealed class LeadByIdSpec : SingleResultSpecification<Lead>
{
    public LeadByIdSpec(int id) => Query.Where(l => l.Id == id);
}

/// <summary>One lead, untracked (for reading it).</summary>
public sealed class LeadReadByIdSpec : SingleResultSpecification<Lead>
{
    public LeadReadByIdSpec(int id) => Query.Where(l => l.Id == id).AsNoTracking();
}

/// <summary>What the inbox can be narrowed by.</summary>
/// <param name="Assigned">"none": nobody was assigned; a user id: the leads assigned to that user (the use case turns "me" into the caller's id).</param>
public sealed record LeadFilter(LeadStatus? Status = null, int? ListingId = null, string? Text = null, string? Assigned = null)
{
    public const string None = "none";
    public const string Me = "me";
}

/// <summary>One page of leads, newest first (by id: SQLite cannot order by DateTimeOffset), untracked; <c>CountAsync</c> gives the total.</summary>
public sealed class LeadsPageSpec : Specification<Lead>
{
    public LeadsPageSpec(LeadFilter filter, int page, int pageSize)
    {
        var q = Query;
        if (filter.Status is { } status) q.Where(l => l.Status == status);
        if (filter.ListingId is { } listing) q.Where(l => l.ListingId == listing);
        if (filter.Assigned == LeadFilter.None) q.Where(l => l.AssignedUserId == null);
        else if (!string.IsNullOrWhiteSpace(filter.Assigned)) q.Where(l => l.AssignedUserId == filter.Assigned);
        if (!string.IsNullOrWhiteSpace(filter.Text))
        {
            var term = filter.Text.Trim().ToLowerInvariant();
            q.Where(l => l.Name.ToLower().Contains(term) || (l.Email != null && l.Email.ToLower().Contains(term)) || (l.Phone != null && l.Phone.Contains(term)));
        }
        q.OrderByDescending(l => l.Id).Skip((page - 1) * pageSize).Take(pageSize).AsNoTracking();
    }
}

/// <summary>Every lead of the filter, newest first, for the export (no paging).</summary>
public sealed class LeadsExportSpec : Specification<Lead>
{
    public LeadsExportSpec(LeadFilter filter, int max)
    {
        if (filter.Status is { } status) Query.Where(l => l.Status == status);
        if (filter.ListingId is { } listing) Query.Where(l => l.ListingId == listing);
        if (filter.Assigned == LeadFilter.None) Query.Where(l => l.AssignedUserId == null);
        else if (!string.IsNullOrWhiteSpace(filter.Assigned)) Query.Where(l => l.AssignedUserId == filter.Assigned);
        Query.OrderByDescending(l => l.Id).Take(max).AsNoTracking();
    }
}

/// <summary>Leads past their retention time.</summary>
public sealed class ExpiredLeadsSpec : Specification<Lead>
{
    public ExpiredLeadsSpec(DateTimeOffset now, int max) => Query.Where(l => l.ExpiresAt <= now).Take(max);
}

/// <summary>Leads received since a time (to cap what an anonymous visitor can flood in).</summary>
public sealed class RecentLeadsSpec : Specification<Lead>
{
    public RecentLeadsSpec(DateTimeOffset since) => Query.Where(l => l.CreatedAt >= since);
}

/// <summary>
/// The leads that wait to be forwarded, oldest first, at most <paramref name="max"/>, tracked (the forwarder changes them). Which of them are due (<c>NextForwardAt</c>
/// has passed) is decided by the forwarder, in memory, so the query is the same on every database engine.
/// </summary>
public sealed class PendingLeadsSpec : Specification<Lead>
{
    public PendingLeadsSpec(int max) => Query.Where(l => l.ForwardStatus == LeadForwardStatus.Pending).OrderBy(l => l.Id).Take(max);
}
