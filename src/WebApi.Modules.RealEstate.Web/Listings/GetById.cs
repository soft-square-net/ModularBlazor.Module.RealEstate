using soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings.GetById;

namespace soft.square.net.WebApi.Modules.RealEstate.Web.Listings;

/// <summary>GET /listings/{id}: one listing with its price history and the statuses it can move to.</summary>
public sealed class GetById : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder listings) =>
        listings.MapGet("/{id:int}", HandleAsync)
            .RequirePermission(RealEstatePermissions.Read)
            .WithName("RealEstate_GetListing");

    private static async Task<Results<Ok<ListingDetailDto>, ProblemHttpResult>> HandleAsync(int id, ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetListingByIdQuery(id), ct)).ToOkResult();
}
