using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Leads;

/// <summary>
/// Who may do what to a lead (phase A2). Like a listing's rights: a tenant-wide grant of the permission covers every lead, a grant on an Organization unit covers the
/// leads of that unit and the units below it (<see cref="Lead.UnitPath"/>), and a lead is its <b>owner's</b> to read and follow up without any grant: the user it is assigned to, or,
/// while it is assigned to nobody, the agent of its listing. Erasing, assigning, forwarding again and exporting are never the owner's by ownership alone.
/// </summary>
public static class LeadAccess
{
    public static string Refusal(string permission) => $"You may not do this to this lead ({permission}).";

    /// <summary>Read it and follow it up: the permission for this lead, or the lead is the caller's own.</summary>
    public static async Task<bool> MayWorkAsync(IAccessScopes access, Lead lead, CancellationToken ct) =>
        (access.UserId is { Length: > 0 } me && lead.IsOwnedBy(me)) || await access.HasPermissionAsync(RealEstatePermissions.Leads, lead.Scopes, ct);

    /// <summary>The permission for this lead (tenant-wide, or on its unit or a unit above it).</summary>
    public static Task<bool> MayAsync(IAccessScopes access, string permission, Lead lead, CancellationToken ct) =>
        access.HasPermissionAsync(permission, lead.Scopes, ct);

    /// <summary>Whether the caller holds the permission tenant-wide (a purge touches every lead).</summary>
    public static async Task<bool> MayTenantWideAsync(IAccessScopes access, string permission, CancellationToken ct) =>
        (await access.ScopesAsync(permission, ct)).Contains(AccessScope.Tenant, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// What the inbox may show: null for everything (a tenant-wide grant), otherwise the units the caller holds the leads permission on, and their own leads.
    /// </summary>
    public static async Task<LeadVisibility?> VisibilityAsync(IAccessScopes access, CancellationToken ct)
    {
        var scopes = await access.ScopesAsync(RealEstatePermissions.Leads, ct);
        if (scopes.Contains(AccessScope.Tenant, StringComparer.OrdinalIgnoreCase)) return null;
        const string unit = "unit:";
        var units = scopes.Where(s => s.StartsWith(unit, StringComparison.OrdinalIgnoreCase) && s.Length > unit.Length).Select(s => s[unit.Length..].ToLowerInvariant());
        return new LeadVisibility(access.UserId ?? "", [.. units]);
    }

    /// <summary>Only the caller's own leads (the "my leads" list: it needs no grant).</summary>
    public static LeadVisibility OwnOnly(IAccessScopes access) => new(access.UserId ?? "", []);
}
