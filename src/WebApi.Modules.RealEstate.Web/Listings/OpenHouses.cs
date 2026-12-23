using soft.square.net.WebApi.Modules.RealEstate.UseCases.OpenHouses;

namespace soft.square.net.WebApi.Modules.RealEstate.Web.Listings;

/// <summary>GET /listings/{id}/open-houses: the listing's open houses, soonest first.</summary>
public sealed class ListOpenHouses : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder listings) =>
        listings.MapGet("/{id:int}/open-houses", HandleAsync)
            .RequirePermission(RealEstatePermissions.Read)
            .WithName("RealEstate_ListOpenHouses");

    private static async Task<Results<Ok<IReadOnlyList<OpenHouseDto>>, ProblemHttpResult>> HandleAsync(int id, ISender sender, CancellationToken ct) =>
        (await sender.Send(new ListOpenHousesQuery(id), ct)).ToOkResult();
}

/// <summary>The request body of a new open house.</summary>
public sealed record OpenHouseRequest(DateTimeOffset StartsAt, DateTimeOffset EndsAt, string? Remarks);

/// <summary>POST /listings/{id}/open-houses: add a time visitors can come without an appointment (shown in the public feed while the listing is on the market).</summary>
public sealed class AddOpenHouse : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder listings) =>
        listings.MapPost("/{id:int}/open-houses", HandleAsync)
            .RequirePermission(RealEstatePermissions.Write)
            .WithName("RealEstate_AddOpenHouse")
            .WithSummary("Add an open house: when it starts and ends, and a short note for visitors.");

    private static async Task<Results<Ok<OpenHouseDto>, ProblemHttpResult>> HandleAsync(int id, OpenHouseRequest body, ISender sender, CancellationToken ct) =>
        (await sender.Send(new AddOpenHouseCommand(id, body.StartsAt, body.EndsAt, body.Remarks), ct)).ToOkResult();
}

/// <summary>DELETE /listings/{id}/open-houses/{openHouseId}: remove one; 204.</summary>
public sealed class DeleteOpenHouse : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder listings) =>
        listings.MapDelete("/{id:int}/open-houses/{openHouseId:int}", HandleAsync)
            .RequirePermission(RealEstatePermissions.Write)
            .WithName("RealEstate_DeleteOpenHouse");

    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(int id, int openHouseId, ISender sender, CancellationToken ct) =>
        (await sender.Send(new DeleteOpenHouseCommand(id, openHouseId), ct)).ToNoContentResult();
}
