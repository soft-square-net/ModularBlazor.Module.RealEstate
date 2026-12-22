using soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings.Edit;

namespace soft.square.net.WebApi.Modules.RealEstate.Web.Listings;

/// <summary>PUT /listings/{id}: change a listing's details; the body carries the version the caller read (409 if it changed since).</summary>
public sealed class Edit : IEndpoint
{
    /// <summary>The request body: the version read and the whole set of details.</summary>
    public sealed record ListingEdit(int Version, ListingInput Details);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder listings) =>
        listings.MapPut("/{id:int}", HandleAsync)
            .RequirePermission(RealEstatePermissions.Write)
            .WithName("RealEstate_EditListing");

    private static async Task<Results<Ok<ListingDetailDto>, ProblemHttpResult>> HandleAsync(int id, ListingEdit edit, ISender sender, CancellationToken ct) =>
        (await sender.Send(new EditListingCommand(id, edit.Version, edit.Details.ToDetails()), ct)).ToOkResult();
}
