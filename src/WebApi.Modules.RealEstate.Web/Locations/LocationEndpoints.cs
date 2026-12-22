using soft.square.net.WebApi.Modules.RealEstate.Core.LocationAggregate;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Locations;

namespace soft.square.net.WebApi.Modules.RealEstate.Web.Locations;

/// <summary>GET /locations?parentId=: the tenant's places in tree order, or the children of one place.</summary>
public sealed class List : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder locations) =>
        locations.MapGet("/", HandleAsync).RequirePermission(RealEstatePermissions.Read).WithName("RealEstate_ListLocations");

    private static async Task<Results<Ok<IReadOnlyList<LocationDto>>, ProblemHttpResult>> HandleAsync(ISender sender, CancellationToken ct, int? parentId = null) =>
        (await sender.Send(new ListLocationsQuery(parentId), ct)).ToOkResult();
}

/// <summary>The request body of a new place.</summary>
public sealed record NewLocation(LocationKind Kind, int? ParentId, string Code, string NameAr, string NameEn);

/// <summary>POST /locations: add a governorate, city or district; 201.</summary>
public sealed class Create : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder locations) =>
        locations.MapPost("/", HandleAsync).RequirePermission(RealEstatePermissions.Write).WithName("RealEstate_CreateLocation");

    private static async Task<Results<Created<LocationDto>, ProblemHttpResult>> HandleAsync(NewLocation body, ISender sender, CancellationToken ct) =>
        (await sender.Send(new CreateLocationCommand(body.Kind, body.ParentId, body.Code, body.NameAr, body.NameEn), ct)).ToCreatedResult(l => $"locations/{l.Id}");
}

/// <summary>The request body of a rename.</summary>
public sealed record LocationRename(int Version, string NameAr, string NameEn);

/// <summary>PUT /locations/{id}: change the names (409 if the place changed since <c>version</c>).</summary>
public sealed class Rename : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder locations) =>
        locations.MapPut("/{id:int}", HandleAsync).RequirePermission(RealEstatePermissions.Write).WithName("RealEstate_RenameLocation");

    private static async Task<Results<Ok<LocationDto>, ProblemHttpResult>> HandleAsync(int id, LocationRename body, ISender sender, CancellationToken ct) =>
        (await sender.Send(new RenameLocationCommand(id, body.Version, body.NameAr, body.NameEn), ct)).ToOkResult();
}

/// <summary>DELETE /locations/{id}?version=: a place with no places under it and no listing in it; 204.</summary>
public sealed class Delete : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder locations) =>
        locations.MapDelete("/{id:int}", HandleAsync).RequirePermission(RealEstatePermissions.Write).WithName("RealEstate_DeleteLocation");

    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(int id, int version, ISender sender, CancellationToken ct) =>
        (await sender.Send(new DeleteLocationCommand(id, version), ct)).ToNoContentResult();
}

/// <summary>POST /locations/seed-egypt: add Egypt's 27 governorates that are missing; the answer is how many were added.</summary>
public sealed class SeedEgypt : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder locations) =>
        locations.MapPost("/seed-egypt", HandleAsync).RequirePermission(RealEstatePermissions.Write).WithName("RealEstate_SeedEgyptLocations");

    private static async Task<Results<Ok<int>, ProblemHttpResult>> HandleAsync(ISender sender, CancellationToken ct) =>
        (await sender.Send(new SeedEgyptCommand(), ct)).ToOkResult();
}
