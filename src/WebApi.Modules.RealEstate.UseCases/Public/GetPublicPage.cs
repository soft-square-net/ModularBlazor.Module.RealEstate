using System.Globalization;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Leads;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.Core.Measures;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Public;

/// <summary>
/// One public page by its address after the module's folder: <c>""</c> is the search (filters from <c>query</c>, a page of results),
/// <c>"12"</c> is a listing that is on the market. Anything else, and a listing that is a draft, sold or withdrawn, is NotFound.
/// <paramref name="Folder"/> is the folder on the site (<c>/ar/properties</c>) the HTML links back to.
/// </summary>
public sealed record GetPublicPageQuery(string? Lang, string? Folder, string? Path, int Page, string? Query) : IQuery<Result<PublicPage>>;

public sealed class GetPublicPageHandler(IReadRepository<Listing> listings, IOptions<RealEstateOptions>? options = null) : IQueryHandler<GetPublicPageQuery, Result<PublicPage>>
{
    public const int PageSize = 12;
    public const int MaxPage = 500;

    public async ValueTask<Result<PublicPage>> Handle(GetPublicPageQuery q, CancellationToken ct)
    {
        var lang = PublicHtml.IsArabic(q.Lang) ? "ar" : "en";
        var folder = SafeFolder(q.Folder);
        var path = (q.Path ?? "").Trim('/');
        if (path.Length == 0) return await SearchAsync(lang, folder, q.Query, Math.Clamp(q.Page, 1, MaxPage), ct);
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
        var filter = new ListingFilter(null, form.Purpose, form.City, form.PropertyType, form.MinPrice, form.MaxPrice, form.MinBedrooms, form.Text, null, PublicOnly: true);
        var spec = new ListingsPageSpec(filter, page, PageSize);
        var items = await listings.ListAsync(spec, ct);
        var total = await listings.CountAsync(spec, ct);
        if (items.Count == 0 && page > 1) return Result.NotFound();
        var qs = form.ToQuery();
        string Address(int p) => (p > 1 ? "?" + (qs.Length > 0 ? qs + "&" : "") + "page=" + p : qs.Length > 0 ? "?" + qs : "");
        var title = PublicHtml.Text(lang, "عقارات للبيع والإيجار", "Properties for sale and rent");
        return new PublicPage(title, PublicHtml.Text(lang, $"{PublicHtml.Number(lang, total)} عقارًا", $"{total} properties"),
            PublicHtml.Search(lang, folder, form, items, total, page, PageSize),
            Address(page), page > 1 ? Address(page - 1) : null, page * PageSize < total ? Address(page + 1) : null,
            NoIndex: qs.Length > 0, [], []);
    }

    private async ValueTask<Result<PublicPage>> DetailAsync(string lang, string folder, int id, CancellationToken ct)
    {
        var l = await listings.FirstOrDefaultAsync(new ListingReadByIdSpec(id), ct);
        if (l is null || !ListingStatuses.IsPublishing(l.Status)) return Result.NotFound();
        var canonical = "/" + l.Id.ToString(CultureInfo.InvariantCulture);
        var form = options?.Value.LeadForm == true ? PublicHtml.LeadForm(lang, folder, l, LeadConsentText(lang), options.Value.PrivacyUrl, null, null) : null;
        return new PublicPage(l.Title, PublicHtml.Describe(lang, l), PublicHtml.Detail(lang, folder, l, form), canonical, null, null, NoIndex: false,
            [new PublicLink(l.Title, canonical)], [PublicHtml.JsonLd(lang, folder, l)]);
    }
}
