using System.Globalization;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.Core.PortalAgencyAggregate;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Public;

/// <summary>
/// One listing on the market as the other modules read it: Module.Seo for the sitemap (<see cref="Id"/>, <see cref="ModifiedAt"/>) and
/// Module.Search for the index (<see cref="Title"/>, <see cref="Summary"/>, <see cref="Text"/>). Public fields only: no owner, agent,
/// lead or price history.
/// </summary>
public sealed record PublicListingEntry(int Id, Guid Key, string Title, string Summary, string Text, string? Cover, DateTimeOffset ModifiedAt, string? ListedBy = null);

/// <summary>One page of <see cref="PublicListingEntry"/>, oldest first, and the total on the market.</summary>
public sealed record PublicListingFeed(IReadOnlyList<PublicListingEntry> Items, int Total, int Page, int PageSize);

public static class PublicFeeds
{
    public const int MaxPageSize = 500;

    public static PublicListingEntry Entry(string lang, Listing l, IReadOnlyDictionary<string, PublicAgency>? agencies = null) =>
        new(l.Id, l.ListingKey, l.Title, PublicHtml.Describe(lang, l), l.PublicRemarks ?? "",
            l.Media.Where(m => m.Kind == Core.ListingAggregate.MediaKind.Photo).OrderBy(m => m.SortOrder).FirstOrDefault()?.Url, l.ModificationTimestamp,
            l.SourceName is { } s && agencies is not null && agencies.TryGetValue(s, out var a) ? a.Name : null);
}

/// <summary>The listings on the market, a page at a time (up to 500). The text is the listing's own public description; the summary is in <paramref name="Lang"/>.</summary>
public sealed record GetPublicFeedQuery(int Page, int PageSize, string? Lang) : IQuery<Result<PublicListingFeed>>;

public sealed class GetPublicFeedHandler(IReadRepository<Listing> listings, IReadRepository<PortalAgency> agencies) : IQueryHandler<GetPublicFeedQuery, Result<PublicListingFeed>>
{
    public async ValueTask<Result<PublicListingFeed>> Handle(GetPublicFeedQuery q, CancellationToken ct)
    {
        var lang = PublicHtml.IsArabic(q.Lang) ? "ar" : "en";
        var page = Math.Clamp(q.Page, 1, 100_000);
        var size = Math.Clamp(q.PageSize, 1, PublicFeeds.MaxPageSize);
        var spec = new PublicFeedSpec(page, size);
        var items = await listings.ListAsync(spec, ct);
        var total = await listings.CountAsync(spec, ct);
        var names = await PublicAgencies.LoadAsync(agencies, lang, ct);
        return new PublicListingFeed([.. items.Select(l => PublicFeeds.Entry(lang, l, names))], total, page, size);
    }
}

/// <summary>One listing that is on the market, for the search index; NotFound for a draft, sold, withdrawn or unknown one.</summary>
public sealed record GetPublicEntryQuery(int Id, string? Lang) : IQuery<Result<PublicListingEntry>>;

public sealed class GetPublicEntryHandler(IReadRepository<Listing> listings, IReadRepository<PortalAgency> agencies) : IQueryHandler<GetPublicEntryQuery, Result<PublicListingEntry>>
{
    public async ValueTask<Result<PublicListingEntry>> Handle(GetPublicEntryQuery q, CancellationToken ct)
    {
        var l = await listings.FirstOrDefaultAsync(new ListingReadByIdSpec(q.Id), ct);
        if (l is null || !ListingStatuses.IsPublishing(l.Status)) return Result.NotFound();
        var lang = PublicHtml.IsArabic(q.Lang) ? "ar" : "en";
        return PublicFeeds.Entry(lang, l, l.SourceName is null ? null : await PublicAgencies.LoadAsync(agencies, lang, ct));
    }
}

/// <summary>An HTML fragment for Module.Widgets to place in a page area.</summary>
public sealed record PublicFragment(string Html);

/// <summary>One listing's card for a post: the finished fragment, and the few fields a studio tile shows. Public fields only.</summary>
public sealed record PublicListingCard(int Id, string Title, string Html);

/// <summary>
/// The card of one listing that is on the market (Active or Coming Soon, not hidden by the portal), for a Content Designer post.
/// Anything else is NotFound, so the page leaves the block out. The title is a level-3 heading (the post's own title is level 1).
/// <paramref name="ShowPrice"/> false leaves the price out of the line.
/// </summary>
public sealed record GetPublicListingCardQuery(int Id, string? Lang, string? Folder, bool ShowPrice = true) : IQuery<Result<PublicListingCard>>;

public sealed class GetPublicListingCardHandler(IReadRepository<Listing> listings, IReadRepository<PortalAgency> agencies) : IQueryHandler<GetPublicListingCardQuery, Result<PublicListingCard>>
{
    public async ValueTask<Result<PublicListingCard>> Handle(GetPublicListingCardQuery q, CancellationToken ct)
    {
        var l = await listings.FirstOrDefaultAsync(new ListingReadByIdSpec(q.Id), ct);
        if (l is null || l.PortalHiddenAt is not null || !ListingStatuses.IsPublishing(l.Status)) return Result.NotFound();
        var lang = PublicHtml.IsArabic(q.Lang) ? "ar" : "en";
        var folder = GetPublicPageHandler.SafeFolder(q.Folder);
        var agencyNames = l.SourceName is null ? null : await PublicAgencies.LoadAsync(agencies, lang, ct);
        return new PublicListingCard(l.Id, l.Title, PublicHtml.Cards(lang, folder, [l], agencyNames, "h3", q.ShowPrice));
    }
}

/// <summary>
/// A listing widget: <c>featured</c> (promoted listings) or <c>latest</c> (newest on the market), at most <paramref name="Limit"/> (1 to 12, default 4),
/// optionally for one purpose (<c>sale</c> or <c>rent</c>), city and property type. An unknown type is NotFound; an empty result is an empty fragment.
/// </summary>
public sealed record GetPublicWidgetQuery(string? Type, string? Lang, string? Folder, int Limit, string? Purpose, string? City, string? PropertyType) : IQuery<Result<PublicFragment>>;

public sealed class GetPublicWidgetHandler(IReadRepository<Listing> listings, IReadRepository<PortalAgency> agencies) : IQueryHandler<GetPublicWidgetQuery, Result<PublicFragment>>
{
    public async ValueTask<Result<PublicFragment>> Handle(GetPublicWidgetQuery q, CancellationToken ct)
    {
        var type = (q.Type ?? "").Trim().ToLowerInvariant();
        if (type is not ("featured" or "latest")) return Result.NotFound();
        var lang = PublicHtml.IsArabic(q.Lang) ? "ar" : "en";
        var folder = GetPublicPageHandler.SafeFolder(q.Folder);
        ListingPurpose? purpose = (q.Purpose ?? "").Trim().ToLowerInvariant() switch { "sale" => ListingPurpose.ForSale, "rent" => ListingPurpose.ForRent, _ => null };
        var spec = new PublicWidgetSpec(type == "featured", purpose, q.City, q.PropertyType, Math.Clamp(q.Limit <= 0 ? 4 : q.Limit, 1, 12));
        var items = await listings.ListAsync(spec, ct);
        return new PublicFragment(items.Count == 0 ? "" : PublicHtml.Cards(lang, folder, items, await PublicAgencies.LoadAsync(agencies, lang, ct)));
    }
}
