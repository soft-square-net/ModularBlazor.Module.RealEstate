using soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Review;

namespace soft.square.net.WebApi.Modules.RealEstate.Web.Listings;

/// <summary>The request body of a submission to review, or a withdrawal from it: the version the caller read.</summary>
public sealed record ReviewRequest(int Version);

/// <summary>POST /listings/{id}/review/submit: submit a draft for review (it needs its unit, a price, a country and a city).</summary>
public sealed class SubmitForReview : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder listings) =>
        listings.MapPost("/{id:int}/review/submit", HandleAsync)
            .RequirePermission(RealEstatePermissions.Write)
            .WithName("RealEstate_SubmitListingForReview")
            .WithSummary("Submit a draft listing for review. Its review workflow (if one is set up) asks the reviewers of its unit.");

    private static async Task<Results<Ok<ListingDetailDto>, ProblemHttpResult>> HandleAsync(int id, ReviewRequest request, ISender sender, CancellationToken ct) =>
        (await sender.Send(new SubmitListingForReviewCommand(id, request.Version), ct)).ToOkResult();
}

/// <summary>POST /listings/{id}/review/withdraw: take a listing back from review, to Draft.</summary>
public sealed class WithdrawFromReview : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder listings) =>
        listings.MapPost("/{id:int}/review/withdraw", HandleAsync)
            .RequirePermission(RealEstatePermissions.Write)
            .WithName("RealEstate_WithdrawListingFromReview")
            .WithSummary("Take a listing back from review, to Draft. A running review is told and ends.");

    private static async Task<Results<Ok<ListingDetailDto>, ProblemHttpResult>> HandleAsync(int id, ReviewRequest request, ISender sender, CancellationToken ct) =>
        (await sender.Send(new WithdrawListingFromReviewCommand(id, request.Version), ct)).ToOkResult();
}
