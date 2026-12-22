using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings.ChangeStatus;

namespace soft.square.net.WebApi.Modules.RealEstate.Web.Listings;

/// <summary>The request body of a status change.</summary>
public sealed record StatusChange(int Version, ListingStatus To, decimal? ClosePrice, DateTimeOffset? HoldUntil = null);

/// <summary>POST /listings/{id}/status: move a listing along its lifecycle, except putting it on the public site (that is Publish).</summary>
public sealed class ChangeStatus : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder listings) =>
        listings.MapPost("/{id:int}/status", HandleAsync)
            .RequirePermission(RealEstatePermissions.Write)
            .WithName("RealEstate_ChangeListingStatus")
            .WithSummary("Move a listing to another status (403 for Active or Coming Soon: use publish).");

    private static async Task<Results<Ok<ListingDetailDto>, ProblemHttpResult>> HandleAsync(int id, StatusChange change, ISender sender, CancellationToken ct) =>
        (await sender.Send(new ChangeListingStatusCommand(id, change.Version, change.To, change.ClosePrice, MayPublish: false, change.HoldUntil), ct)).ToOkResult();
}

/// <summary>The request body of a publish.</summary>
public sealed record PublishRequest(int Version, bool ComingSoon = false);

/// <summary>POST /listings/{id}/publish: put a listing on the public site, as Active (or Coming Soon).</summary>
public sealed class Publish : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder listings) =>
        listings.MapPost("/{id:int}/publish", HandleAsync)
            .RequirePermission(RealEstatePermissions.Publish)
            .WithName("RealEstate_PublishListing")
            .WithSummary("Make a listing Active (or Coming Soon); it needs a price, a country and a city.");

    private static async Task<Results<Ok<ListingDetailDto>, ProblemHttpResult>> HandleAsync(int id, PublishRequest request, ISender sender, CancellationToken ct) =>
        (await sender.Send(new ChangeListingStatusCommand(id, request.Version, request.ComingSoon ? ListingStatus.ComingSoon : ListingStatus.Active, null, MayPublish: true), ct)).ToOkResult();
}
