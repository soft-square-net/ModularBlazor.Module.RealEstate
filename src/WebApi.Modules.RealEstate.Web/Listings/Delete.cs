using soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings.Delete;

namespace soft.square.net.WebApi.Modules.RealEstate.Web.Listings;

/// <summary>DELETE /listings/{id}?version=: delete a draft listing at the version the caller read; 204. Others are withdrawn or canceled.</summary>
public sealed class Delete : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder listings) =>
        listings.MapDelete("/{id:int}", HandleAsync)
            .RequirePermission(RealEstatePermissions.Write)
            .WithName("RealEstate_DeleteListing");

    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(int id, int version, ISender sender, CancellationToken ct) =>
        (await sender.Send(new DeleteListingCommand(id, version), ct)).ToNoContentResult();
}
