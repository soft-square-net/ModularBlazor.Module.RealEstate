using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings;

/// <summary>A listing in a list. <see cref="Version"/> goes back with an edit, a status change or a delete.</summary>
public sealed record ListingDto(
    int Id, Guid ListingKey, ListingStatus Status, string Title, ListingPurpose Purpose, string PropertyType, string? PropertySubType,
    decimal? ListPrice, string Currency, int? BedroomsTotal, int? BathroomsTotalInteger, decimal? LivingArea,
    string? Country, string? City, int? LocationId, DateTimeOffset ModificationTimestamp, int Version)
{
    public static ListingDto From(Listing l) =>
        new(l.Id, l.ListingKey, l.Status, l.Title, l.Purpose, l.PropertyType, l.PropertySubType, l.ListPrice, l.Currency,
            l.BedroomsTotal, l.BathroomsTotalInteger, l.LivingArea, l.Country, l.City, l.LocationId, l.ModificationTimestamp, l.Version);
}

/// <summary>One media entry.</summary>
public sealed record ListingMediaDto(MediaKind Kind, string Url, string? AssetId, string? Caption, int SortOrder);

/// <summary>One entry of the price history.</summary>
public sealed record PriceChangeDto(decimal? OldPrice, decimal NewPrice, string Currency, string ChangedBy, DateTimeOffset ChangedAt);

/// <summary>A whole listing: every detail, the price history and the statuses it can move to next.</summary>
public sealed record ListingDetailDto(
    int Id, Guid ListingKey, ListingStatus Status, string Title, ListingPurpose Purpose, string PropertyType, string? PropertySubType,
    decimal? ListPrice, decimal? OriginalListPrice, decimal? ClosePrice, string Currency, int? BedroomsTotal, int? BathroomsTotalInteger,
    decimal? LivingArea, int? YearBuilt, bool? Furnished, string? Country, string? StateOrProvince, string? City, int? LocationId, string? UnparsedAddress,
    decimal? Latitude, decimal? Longitude, string? PublicRemarks, Guid? PostPublicId, string ListAgentKey, DateTimeOffset? OnMarketDate,
    DateTimeOffset? ExpirationDate, DateTimeOffset CreatedAt, DateTimeOffset ModificationTimestamp, int Version,
    IReadOnlyList<PriceChangeDto> PriceHistory, IReadOnlyList<ListingStatus> NextStatuses, IReadOnlyList<ListingMediaDto> Media,
    DateTimeOffset? HoldUntil = null, bool IsFeatured = false, DateTimeOffset? FeaturedUntil = null, bool IsSponsored = false,
    Guid? UnitId = null, string? UnitPath = null,
    bool ReviewLive = false, string? ReviewNote = null, string? ReviewedBy = null, DateTimeOffset? ReviewedAt = null)
{
    public static ListingDetailDto From(Listing l) =>
        new(l.Id, l.ListingKey, l.Status, l.Title, l.Purpose, l.PropertyType, l.PropertySubType, l.ListPrice, l.OriginalListPrice, l.ClosePrice,
            l.Currency, l.BedroomsTotal, l.BathroomsTotalInteger, l.LivingArea, l.YearBuilt, l.Furnished, l.Country, l.StateOrProvince, l.City, l.LocationId,
            l.UnparsedAddress, l.Latitude, l.Longitude, l.PublicRemarks, l.PostPublicId, l.ListAgentKey, l.OnMarketDate, l.ExpirationDate,
            l.CreatedAt, l.ModificationTimestamp, l.Version,
            [.. l.PriceHistory.OrderBy(c => c.ChangedAt).ThenBy(c => c.Id).Select(c => new PriceChangeDto(c.OldPrice, c.NewPrice, c.Currency, c.ChangedBy, c.ChangedAt))],
            ListingStatuses.Next(l.Status),
            [.. l.Media.OrderBy(m => m.SortOrder).Select(m => new ListingMediaDto(m.Kind, m.Url, m.AssetId, m.Caption, m.SortOrder))],
            l.HoldUntil, l.IsFeatured, l.FeaturedUntil, l.IsSponsored, l.UnitId, l.UnitPath,
            l.ReviewLive, l.ReviewNote, l.ReviewedBy, l.ReviewedAt);
}

/// <summary>One page of listings and the total across all pages.</summary>
public sealed record ListingPage(IReadOnlyList<ListingDto> Items, int Page, int PageSize, int Total);

/// <summary>Small helpers the listing use cases share.</summary>
public static class ListingResults
{
    /// <summary>Checks a requested page against the module's settings.</summary>
    public static Result CheckPage(int page, int pageSize, int maxPageSize) =>
        page < 1 ? Result.Invalid(new ValidationError(nameof(page), "The page starts at 1."))
        : pageSize < 1 || pageSize > maxPageSize ? Result.Invalid(new ValidationError(nameof(pageSize), $"The page size is 1 to {maxPageSize}."))
        : Result.Success();

    public static string NotFoundMessage(int id) => $"Listing {id} was not found.";

    public static string StaleMessage(int id, int current, int read) =>
        $"Listing {id} is at version {current}, not {read}; reload it and try again.";
}
