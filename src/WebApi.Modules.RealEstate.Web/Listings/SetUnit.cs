using soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings.SetUnit;

namespace soft.square.net.WebApi.Modules.RealEstate.Web.Listings;

/// <summary>The request body of a unit change: both null takes the listing out of its unit.</summary>
public sealed record UnitChange(int Version, Guid? UnitId, string? UnitPath);

/// <summary>PUT /listings/{id}/unit: put a listing in an Organization unit (or take it out); rights granted on the unit then cover it.</summary>
public sealed class SetUnit : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder listings) =>
        listings.MapPut("/{id:int}/unit", HandleAsync)
            .RequirePermission(RealEstatePermissions.Publish)
            .WithName("RealEstate_SetListingUnit")
            .WithSummary("Put a listing in an Organization unit (path /{root}/.../{unit}, 32-digit ids), or take it out with null.");

    private static async Task<Results<Ok<ListingDetailDto>, ProblemHttpResult>> HandleAsync(int id, UnitChange change, ISender sender, CancellationToken ct) =>
        (await sender.Send(new SetListingUnitCommand(id, change.Version, change.UnitId, change.UnitPath), ct)).ToOkResult();
}
