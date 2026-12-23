using System.Linq.Expressions;

namespace soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate.Specifications;

/// <summary>
/// What a caller may see of the inbox. <see cref="UnitIds"/> are the units they hold the leads permission on (a tenant-wide grant is no visibility at all: null is passed
/// instead): the leads of those units and below, plus the caller's own (assigned to them, or assigned to nobody and about their own listing).
/// </summary>
public sealed record LeadVisibility(string Me, IReadOnlyList<string> UnitIds);

internal static class LeadVisible
{
    public static Expression<Func<Lead, bool>> To(LeadVisibility v)
    {
        var me = v.Me;
        var l = Expression.Parameter(typeof(Lead), "l");
        var assigned = Expression.Property(l, nameof(Lead.AssignedUserId));
        var nothing = Expression.Constant(null, typeof(string));
        Expression body = Expression.OrElse(
            Expression.Equal(assigned, Expression.Constant(me, typeof(string))),
            Expression.AndAlso(Expression.Equal(assigned, nothing), Expression.Equal(Expression.Property(l, nameof(Lead.AgentKey)), Expression.Constant(me))));
        var path = Expression.Property(l, nameof(Lead.UnitPath));
        var contains = typeof(string).GetMethod(nameof(string.Contains), [typeof(string)])!;
        foreach (var id in v.UnitIds.Where(id => id.Length == 32).Distinct())
        {
            var holds = Expression.AndAlso(Expression.NotEqual(path, nothing), Expression.Call(path, contains, Expression.Constant("/" + id)));
            body = Expression.OrElse(body, holds);
        }
        return Expression.Lambda<Func<Lead, bool>>(body, l);
    }
}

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
    public LeadsPageSpec(LeadFilter filter, int page, int pageSize, LeadVisibility? visibility = null)
    {
        var q = Query;
        if (visibility is not null) q.Where(LeadVisible.To(visibility));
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
    public LeadsExportSpec(LeadFilter filter, int max, LeadVisibility? visibility = null)
    {
        if (visibility is not null) Query.Where(LeadVisible.To(visibility));
        if (filter.Status is { } status) Query.Where(l => l.Status == status);
        if (filter.ListingId is { } listing) Query.Where(l => l.ListingId == listing);
        if (filter.Assigned == LeadFilter.None) Query.Where(l => l.AssignedUserId == null);
        else if (!string.IsNullOrWhiteSpace(filter.Assigned)) Query.Where(l => l.AssignedUserId == filter.Assigned);
        Query.OrderByDescending(l => l.Id).Take(max).AsNoTracking();
    }
}

/// <summary>The leads of the listings in the unit at <paramref name="path"/> or below it, tracked (to rebase their paths when it moves).</summary>
public sealed class LeadsInUnitTreeSpec : Specification<Lead>
{
    public LeadsInUnitTreeSpec(string path)
    {
        var below = path + "/";
        Query.Where(l => l.UnitPath != null && (l.UnitPath == path || l.UnitPath.StartsWith(below)));
    }
}

/// <summary>The leads about one listing, tracked (to follow the listing's unit).</summary>
public sealed class LeadsOfListingSpec : Specification<Lead>
{
    public LeadsOfListingSpec(int listingId) => Query.Where(l => l.ListingId == listingId);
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
