using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings;

/// <summary>
/// The per-listing rights checks. The endpoints only ask that the caller holds a permission somewhere; here it is checked
/// for this listing: a grant that is tenant-wide covers every listing, a grant on an Organization unit covers the listings
/// of that unit and the units below it, and whoever holds the permission at all may use it on the listings they own
/// (<see cref="Listing.ListAgentKey"/>), so an agent with a grant on nothing in particular still works on their own.
/// </summary>
public static class ListingAccess
{
    public static string Refusal(string permission) => $"You may not do this to this listing ({permission}).";

    /// <summary>Whether the caller holds <paramref name="permission"/> for this listing now.</summary>
    public static async Task<bool> MayAsync(IAccessScopes access, string permission, Listing listing, CancellationToken ct) =>
        await access.HasPermissionAsync(permission, listing.Scopes, ct)
        || (access.UserId is { Length: > 0 } me && me == listing.ListAgentKey && await access.HasPermissionAsync(permission, ct));

    /// <summary>
    /// What a staff list may show the caller: null for everything (a tenant-wide grant), otherwise their own listings and the
    /// listings of the units they hold the permission on.
    /// </summary>
    public static async Task<ListingVisibility?> VisibilityAsync(IAccessScopes access, string permission, CancellationToken ct)
    {
        var scopes = await access.ScopesAsync(permission, ct);
        if (scopes.Contains(AccessScope.Tenant, StringComparer.OrdinalIgnoreCase)) return null;
        const string unit = "unit:";
        var units = scopes.Where(s => s.StartsWith(unit, StringComparison.OrdinalIgnoreCase) && s.Length > unit.Length).Select(s => s[unit.Length..].ToLowerInvariant());
        return new ListingVisibility(access.UserId ?? "", [.. units]);
    }
}
