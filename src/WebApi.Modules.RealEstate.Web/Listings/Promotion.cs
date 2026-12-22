using soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings.Lifecycle;

namespace soft.square.net.WebApi.Modules.RealEstate.Web.Listings;

/// <summary>The request body of a promotion: until when, and whether it was paid for (the public page then says "Sponsored").</summary>
public sealed record FeatureRequest(int Version, DateTimeOffset Until, bool Sponsored = false);

/// <summary>
/// The promotion of a listing (shown first in the public search) and the lifecycle run. All need <c>realestate.publish</c>:
/// <c>PUT /listings/{id}/featured</c>, <c>DELETE /listings/{id}/featured?version=</c>, <c>POST /listings/lifecycle/run</c>.
/// </summary>
public static class Promotion
{
    public static void Map(IEndpointRouteBuilder listings)
    {
        listings.MapPut("/{id:int}/featured", async (int id, FeatureRequest request, ISender sender, CancellationToken ct) =>
                (await sender.Send(new FeatureListingCommand(id, request.Version, request.Until, request.Sponsored), ct)).ToOkResult())
            .RequirePermission(RealEstatePermissions.Publish)
            .WithName("RealEstate_FeatureListing")
            .WithSummary("Promote a listing on the market until a date (shown first in the public search); sponsored marks a paid promotion.");

        listings.MapDelete("/{id:int}/featured", async (int id, int version, ISender sender, CancellationToken ct) =>
                (await sender.Send(new UnfeatureListingCommand(id, version), ct)).ToOkResult())
            .RequirePermission(RealEstatePermissions.Publish)
            .WithName("RealEstate_UnfeatureListing")
            .WithSummary("End a promotion now.");

        listings.MapPost("/lifecycle/run", async (ISender sender, CancellationToken ct) =>
                (await sender.Send(new RunListingLifecycleCommand(), ct)).ToOkResult())
            .RequirePermission(RealEstatePermissions.Publish)
            .WithName("RealEstate_RunListingLifecycle")
            .WithSummary("Apply time now: release ended holds, expire listings past their expiration date, end ended promotions (up to 500 a call). The module also does this by itself.");
    }
}
