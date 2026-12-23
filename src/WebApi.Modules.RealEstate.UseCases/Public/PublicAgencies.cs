using soft.square.net.WebApi.Modules.RealEstate.Core.PortalAgencyAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.PortalAgencyAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Public;

/// <summary>What a visitor may know of a portal agency: its public name in the page's language and its public business details. Nothing of how it is connected.</summary>
public sealed record PublicAgency(string Slug, string Name, string? Phone, string? Website, string SourceName)
{
    /// <summary>The agency's own website, only when it is an https address; never a script or a relative link.</summary>
    public string? SafeWebsite => Website is { Length: > 0 } w && w.StartsWith("https://", StringComparison.OrdinalIgnoreCase) && PublicHtml.IsSafeLink(w) ? w : null;
}

public static class PublicAgencies
{
    /// <summary>The agencies that are switched on and not deleted, by their source name (<c>agency:slug</c>). A listing of any other source shows no "Listed by".</summary>
    public static async Task<IReadOnlyDictionary<string, PublicAgency>> LoadAsync(IReadRepository<PortalAgency> agencies, string lang, CancellationToken ct)
    {
        var list = await agencies.ListAsync(new EnabledPortalAgenciesSpec(), ct);
        return list.ToDictionary(a => a.SourceName, a => Of(a, lang), StringComparer.Ordinal);
    }

    public static PublicAgency Of(PortalAgency a, string lang)
    {
        var name = lang == "ar" ? (a.NameAr.Length > 0 ? a.NameAr : a.NameEn) : (a.NameEn.Length > 0 ? a.NameEn : a.NameAr);
        return new PublicAgency(a.Slug, name, a.Phone, a.Website, a.SourceName);
    }

    /// <summary>An agency's short name in a public address: lower-case letters, digits and hyphens only (what the registry allows); anything else is not a name.</summary>
    public static string? ValidSlug(string? slug) =>
        slug is { Length: > 0 and <= PortalAgency.SlugMaxLength } && slug.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-') ? slug : null;
}
