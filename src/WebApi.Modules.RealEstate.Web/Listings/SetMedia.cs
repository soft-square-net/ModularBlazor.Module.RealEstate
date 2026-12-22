using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings.SetMedia;

namespace soft.square.net.WebApi.Modules.RealEstate.Web.Listings;

/// <summary>PUT /listings/{id}/media: replace the listing's photos, floor plans, brochures and tours (409 if the version changed since).</summary>
public sealed class SetMedia : IEndpoint
{
    /// <summary>The request body: the version read and the whole ordered set of media.</summary>
    public sealed record MediaEdit(int Version, IReadOnlyList<MediaInput> Items);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder listings) =>
        listings.MapPut("/{id:int}/media", HandleAsync)
            .RequirePermission(RealEstatePermissions.Write)
            .WithName("RealEstate_SetListingMedia")
            .WithSummary("Replace a listing's photos, floor plans, brochures and 360 tours; the order given is the order shown.");

    private static async Task<Results<Ok<ListingDetailDto>, ProblemHttpResult>> HandleAsync(int id, MediaEdit edit, ISender sender, CancellationToken ct) =>
        (await sender.Send(new SetListingMediaCommand(id, edit.Version, edit.Items), ct)).ToOkResult();
}
