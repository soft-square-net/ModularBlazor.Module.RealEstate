using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings.List;

namespace soft.square.net.WebApi.Modules.RealEstate.Web.Listings;

/// <summary>GET /listings: one page of the tenant's listings, newest first, optionally narrowed.</summary>
public sealed class List : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder listings) =>
        listings.MapGet("/", HandleAsync)
            .RequirePermission(RealEstatePermissions.Read)
            .WithName("RealEstate_ListListings")
            .WithSummary("One page of listings, newest first; narrow by status, purpose, city, type, price, bedrooms, text or source (an import source, or agency:slug for a portal agency).");

    private static async Task<Results<Ok<ListingPage>, ProblemHttpResult>> HandleAsync(ISender sender, CancellationToken ct,
        int page = 1, int pageSize = 20, ListingStatus? status = null, ListingPurpose? purpose = null, string? city = null,
        string? propertyType = null, decimal? minPrice = null, decimal? maxPrice = null, int? minBedrooms = null, string? text = null, int? locationId = null, string? source = null) =>
        (await sender.Send(new ListListingsQuery(new ListingFilter(status, purpose, city, propertyType, minPrice, maxPrice, minBedrooms, text, locationId, SourceName: source), page, pageSize), ct)).ToOkResult();
}
