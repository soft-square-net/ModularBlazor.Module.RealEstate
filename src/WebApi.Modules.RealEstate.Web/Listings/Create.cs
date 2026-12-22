using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings.Create;

namespace soft.square.net.WebApi.Modules.RealEstate.Web.Listings;

/// <summary>POST /listings: write a new draft listing; 201 with it. The caller becomes its agent.</summary>
public sealed class Create : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder listings) =>
        listings.MapPost("/", HandleAsync)
            .RequirePermission(RealEstatePermissions.Write)
            .WithName("RealEstate_CreateListing");

    private static async Task<Results<Created<ListingDetailDto>, ProblemHttpResult>> HandleAsync(ListingInput request, ISender sender, CancellationToken ct) =>
        (await sender.Send(new CreateListingCommand(request.ToDetails()), ct)).ToCreatedResult(l => $"listings/{l.Id}");
}

/// <summary>What the API takes for a listing's details (area in square metres, prices in <c>currency</c>).</summary>
public sealed record ListingInput(
    string Title,
    ListingPurpose Purpose,
    string PropertyType,
    string? PropertySubType,
    decimal? ListPrice,
    string Currency,
    int? BedroomsTotal,
    int? BathroomsTotalInteger,
    decimal? LivingArea,
    int? YearBuilt,
    bool? Furnished,
    string? Country,
    string? StateOrProvince,
    string? City,
    string? UnparsedAddress,
    decimal? Latitude,
    decimal? Longitude,
    string? PublicRemarks,
    DateTimeOffset? ExpirationDate,
    Guid? PostPublicId,
    int? LocationId = null)
{
    public ListingDetails ToDetails() =>
        new(Title, Purpose, PropertyType, PropertySubType, ListPrice, Currency, BedroomsTotal, BathroomsTotalInteger, LivingArea, YearBuilt,
            Furnished, Country, StateOrProvince, City, UnparsedAddress, Latitude, Longitude, PublicRemarks, ExpirationDate, PostPublicId, LocationId);
}
