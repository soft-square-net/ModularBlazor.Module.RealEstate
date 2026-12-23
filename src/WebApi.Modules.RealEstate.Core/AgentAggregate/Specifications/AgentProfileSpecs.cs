namespace soft.square.net.WebApi.Modules.RealEstate.Core.AgentAggregate.Specifications;

/// <summary>The caller's own profile, tracked (to change or delete it).</summary>
public sealed class AgentProfileByUserSpec : SingleResultSpecification<AgentProfile>
{
    public AgentProfileByUserSpec(string userId) => Query.Where(p => p.UserId == userId);
}

/// <summary>The profile the feed calls <paramref name="key"/>, untracked.</summary>
public sealed class AgentProfileByKeySpec : SingleResultSpecification<AgentProfile>
{
    public AgentProfileByKeySpec(Guid key) => Query.Where(p => p.MemberKey == key).AsNoTracking();
}

/// <summary>A page of public profiles in the order of their ids (stable while profiles come and go); <paramref name="take"/> 0 with <paramref name="paged"/> false is for counting.</summary>
public sealed class AgentProfilesPageSpec : Specification<AgentProfile>
{
    public AgentProfilesPageSpec(int skip, int take, bool paged = true)
    {
        Query.OrderBy(p => p.Id).AsNoTracking();
        if (paged) Query.Skip(skip).Take(take);
    }
}

/// <summary>The profiles of these users, untracked (to name the agents of a page of listings).</summary>
public sealed class AgentProfilesByUsersSpec : Specification<AgentProfile>
{
    public AgentProfilesByUsersSpec(IReadOnlyCollection<string> userIds) => Query.Where(p => userIds.Contains(p.UserId)).AsNoTracking();
}

/// <summary>The profiles of everyone who named this agency (an Organization unit id), untracked.</summary>
public sealed class AgentProfilesByOfficeSpec : Specification<AgentProfile>
{
    public AgentProfilesByOfficeSpec(Guid unit) => Query.Where(p => p.OfficeUnitId == unit).AsNoTracking();
}

/// <summary>Everyone who named an agency, in id order (to list the agencies; an agency is as many people as chose it).</summary>
public sealed class AgentProfilesWithOfficeSpec : Specification<AgentProfile>
{
    public AgentProfilesWithOfficeSpec() => Query.Where(p => p.OfficeUnitId != null).OrderBy(p => p.Id).AsNoTracking();
}
