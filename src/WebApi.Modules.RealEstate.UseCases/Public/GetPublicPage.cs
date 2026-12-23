using System.Globalization;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Leads;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.Core.Measures;
using soft.square.net.WebApi.Modules.RealEstate.Core.PortalAgencyAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.PortalAgencyAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Public;

/// <summary>
/// One public page by its address after the module's folder: <c>""</c> is the search (filters from <c>query</c>, a page of results),
/// <c>"12"</c> is a listing that is on the market. Anything else, and a listing that is a draft, sold or withdrawn, is NotFound.
/// <paramref name="Folder"/> is the folder on the site (<c>/ar/properties</c>) the HTML links back to.
/// </summary>
public sealed record GetPublicPageQuery(string? Lang, string? Folder, string? Path, int Page, string? Query) : IQuery<Result<PublicPage>>;

public sealed class GetPublicPageHandler(IReadRepository<Listing> listings, IReadRepository<PortalAgency> agencies, IOptions<RealEstateOptions>? options = null) : IQueryHandler<GetPublicPageQuery, Result<PublicPage>>
{
    public const int PageSize = 12;
    public const int MaxPage = 500;

    public async ValueTask<Result<PublicPage>> Handle(GetPublicPageQuery q, CancellationToken ct)
    {
        var lang = PublicHtml.IsArabic(q.Lang) ? "ar" : "en";
        var folder = SafeFolder(q.Folder);
        var path = (q.Path ?? "").Trim('/');
        if (path.Length == 0) return await SearchAsync(lang, folder, q.Query, Math.Clamp(q.Page, 1, MaxPage), ct);
        if (path == PublicHtml.AgenciesPath) return await AgenciesAsync(lang, folder, ct);
        if (path.StartsWith(PublicHtml.AgenciesPath + "/", StringComparison.Ordinal) && !path[(PublicHtml.AgenciesPath.Length + 1)..].Contains('/'))
            return await AgencyAsync(lang, folder, path[(PublicHtml.AgenciesPath.Length + 1)..], q.Query, Math.Clamp(q.Page, 1, MaxPage), ct);
        if (int.TryParse(path, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0) return await DetailAsync(lang, folder, id, ct);
        return Result.NotFound();
    }

    /// <summary>The folder is only ever used as a link prefix: one address of the site, no scheme or host.</summary>
    public static string SafeFolder(string? folder) =>
        folder is { Length: > 1 and <= 200 } && folder[0] == '/' && folder[1] != '/' && folder.All(c => c > ' ' && c is not ('"' or '<' or '>' or '\\' or '?' or '#')) ? folder : "/properties";

    private string LeadConsentText(string lang) => LeadConsent.For(lang, Math.Clamp(options?.Value.LeadRetentionMonths ?? 24, 1, 120));

    private async ValueTask<Result<PublicPage>> SearchAsync(string lang, string folder, string? query, int page, CancellationToken ct)
    {
        var form = SearchForm.Parse(query);
        var filter = new ListingFilter(null, form.Purpose, form.City, form.PropertyType, form.MinPrice, form.MaxPrice, form.MinBedrooms, form.Text, null, PublicOnly: true,
            SourceName: form.Agency is null ? null : PortalAgency.SourcePrefix + form.Agency);
        var spec = new ListingsPageSpec(filter, page, PageSize);
        var items = await listings.ListAsync(spec, ct);
        var total = await listings.CountAsync(spec, ct);
        if (items.Count == 0 && page > 1) return Result.NotFound();
        var qs = form.ToQuery();
        string Address(int p) => (p > 1 ? "?" + (qs.Length > 0 ? qs + "&" : "") + "page=" + p : qs.Length > 0 ? "?" + qs : "");
        var title = PublicHtml.Text(lang, "عقارات للبيع والإيجار", "Properties for sale and rent");
        return new PublicPage(title, PublicHtml.Text(lang, $"{PublicHtml.Number(lang, total)} عقارًا", $"{total} properties"),
            PublicHtml.Search(lang, folder, form, items, total, page, PageSize, await PublicAgencies.LoadAsync(agencies, lang, ct)),
            Address(page), page > 1 ? Address(page - 1) : null, page * PageSize < total ? Address(page + 1) : null,
            NoIndex: qs.Length > 0, [], []);
    }

    private async ValueTask<Result<PublicPage>> DetailAsync(string lang, string folder, int id, CancellationToken ct)
    {
        var l = await listings.FirstOrDefaultAsync(new ListingReadByIdSpec(id), ct);
        if (l is null || !ListingStatuses.IsPublishing(l.Status)) return Result.NotFound();
        var canonical = "/" + l.Id.ToString(CultureInfo.InvariantCulture);
        var agency = l.SourceName is null ? null
            : (await PublicAgencies.LoadAsync(agencies, lang, ct)).GetValueOrDefault(l.SourceName);
        var form = options?.Value.LeadForm == true ? PublicHtml.LeadForm(lang, folder, l, LeadConsentText(lang), options.Value.PrivacyUrl, null, null) : null;
        return new PublicPage(l.Title, PublicHtml.Describe(lang, l), PublicHtml.Detail(lang, folder, l, form, agency), canonical, null, null, NoIndex: false,
            [new PublicLink(l.Title, canonical)], [PublicHtml.JsonLd(lang, folder, l, agency)]);
    }
    /// <summary>The agencies that publish on this portal: those switched on and not deleted, by their short name.</summary>
    private async ValueTask<Result<PublicPage>> AgenciesAsync(string lang, string folder, CancellationToken ct)
    {
        var list = (await PublicAgencies.LoadAsync(agencies, lang, ct)).Values.OrderBy(a => a.Slug, StringComparer.Ordinal).ToList();
        var title = PublicHtml.Text(lang, "الوكالات العقارية", "Real estate agencies");
        return new PublicPage(title, PublicHtml.Text(lang, $"{PublicHtml.Number(lang, list.Count)} وكالة", $"{list.Count} agencies"),
            PublicHtml.AgenciesList(lang, folder, list), "/" + PublicHtml.AgenciesPath, null, null, NoIndex: false,
            [new PublicLink(title, "/" + PublicHtml.AgenciesPath)], []);
    }

    /// <summary>One agency: its public details and its listings on the market, searched like the portal's own (the agency is fixed by the address). A deleted or switched-off agency is NotFound.</summary>
    private async ValueTask<Result<PublicPage>> AgencyAsync(string lang, string folder, string slug, string? query, int page, CancellationToken ct)
    {
        if (PublicAgencies.ValidSlug(slug) is null) return Result.NotFound();
        var agency = await agencies.FirstOrDefaultAsync(new PortalAgencyBySlugSpec(slug), ct);
        if (agency is null || !agency.Enabled || agency.DeletedAt is not null) return Result.NotFound();
        var shown = PublicAgencies.Of(agency, lang);
        var form = SearchForm.Parse(query) with { Agency = null }; // the address names the agency; it is not part of the query
        var filter = new ListingFilter(null, form.Purpose, form.City, form.PropertyType, form.MinPrice, form.MaxPrice, form.MinBedrooms, form.Text, null, PublicOnly: true,
            SourceName: agency.SourceName);
        var spec = new ListingsPageSpec(filter, page, PageSize);
        var items = await listings.ListAsync(spec, ct);
        var total = await listings.CountAsync(spec, ct);
        if (items.Count == 0 && page > 1) return Result.NotFound();
        var qs = form.ToQuery();
        var self = "/" + PublicHtml.AgenciesPath + "/" + slug;
        string Address(int p) => self + (p > 1 ? "?" + (qs.Length > 0 ? qs + "&" : "") + "page=" + p : qs.Length > 0 ? "?" + qs : "");
        var byName = new Dictionary<string, PublicAgency> { [shown.SourceName] = shown };
        var html = "<section class=\"re-agency\">" + PublicHtml.AgencyContact(lang, shown) + "</section>"
            + PublicHtml.Search(lang, folder, form, items, total, page, PageSize, byName, formAction: folder + self);
        return new PublicPage(shown.Name, PublicHtml.Text(lang, $"{PublicHtml.Number(lang, total)} عقارًا", $"{total} properties"), html,
            Address(page), page > 1 ? Address(page - 1) : null, page * PageSize < total ? Address(page + 1) : null, NoIndex: qs.Length > 0,
            [new PublicLink(PublicHtml.Text(lang, "الوكالات العقارية", "Real estate agencies"), "/" + PublicHtml.AgenciesPath), new PublicLink(shown.Name, self)], []);
    }
}
