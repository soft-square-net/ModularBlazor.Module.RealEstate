using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.Core.Measures;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings.List;

/// <summary>One page of the tenant's listings, newest first, narrowed by the filter.</summary>
public sealed record ListListingsQuery(ListingFilter Filter, int Page = 1, int PageSize = 20) : IQuery<Result<ListingPage>>;

public sealed class ListListingsHandler(IReadRepository<Listing> listings, IAccessScopes access, IOptions<RealEstateOptions> options)
    : IQueryHandler<ListListingsQuery, Result<ListingPage>>
{
    public const int MinTextLength = 2;

    public async ValueTask<Result<ListingPage>> Handle(ListListingsQuery query, CancellationToken ct)
    {
        var paging = ListingResults.CheckPage(query.Page, query.PageSize, options.Value.MaxPageSize);
        if (!paging.IsSuccess) return paging.As<ListingPage>();
        var filter = query.Filter;
        if (filter.Text is { } raw && raw.Trim().Length is > 0 and < MinTextLength)
            return Result<ListingPage>.Invalid(new ValidationError(nameof(filter.Text), $"Search for at least {MinTextLength} characters."));
        if (filter.MinPrice > filter.MaxPrice)
            return Result<ListingPage>.Invalid(new ValidationError(nameof(filter.MinPrice), "The lowest price is above the highest."));
        // Arabic digits in a search ("٣٠٠") match what is stored in ASCII.
        filter = filter with { Text = filter.Text is null ? null : ArabicDigits.Normalize(filter.Text) };

        var visibility = await ListingAccess.VisibilityAsync(access, RealEstatePermissions.Read, ct);
        var spec = new ListingsPageSpec(filter, query.Page, query.PageSize, visibility);
        var items = await listings.ListAsync(spec, ct);
        var total = await listings.CountAsync(spec, ct); // counts without the paging
        return new ListingPage([.. items.Select(ListingDto.From)], query.Page, query.PageSize, total);
    }
}
