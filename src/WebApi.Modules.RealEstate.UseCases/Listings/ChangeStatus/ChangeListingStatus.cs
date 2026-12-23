using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings.ChangeStatus;

/// <summary>
/// Move a listing along its lifecycle. <paramref name="MayPublish"/> is true only from the publish endpoint, which
/// needs <c>realestate.publish</c>: without it, a move that puts the listing on the public site (Active, Coming Soon)
/// is refused. <paramref name="ClosePrice"/> is required to close. <paramref name="HoldUntil"/> (only for Hold, at most 90 days ahead)
/// is when the lifecycle job puts the listing back on the market; without it the hold lasts until someone releases it.
/// </summary>
public sealed record ChangeListingStatusCommand(int Id, int Version, ListingStatus To, decimal? ClosePrice, bool MayPublish, DateTimeOffset? HoldUntil = null)
    : ICommand<Result<ListingDetailDto>>;

public sealed class ChangeListingStatusHandler(IRepository<Listing> listings, IAccessScopes access, IIntegrationEvents events, IOptions<RealEstateOptions> options, TimeProvider clock)
    : ICommandHandler<ChangeListingStatusCommand, Result<ListingDetailDto>>
{
    public async ValueTask<Result<ListingDetailDto>> Handle(ChangeListingStatusCommand command, CancellationToken ct)
    {
        if (ListingStatuses.IsPublishing(command.To) && !command.MayPublish)
            return Result<ListingDetailDto>.Forbidden("Publishing a listing needs the realestate.publish permission.");
        var listing = await listings.FirstOrDefaultAsync(new ListingByIdSpec(command.Id), ct);
        if (listing is null) return Result<ListingDetailDto>.NotFound(ListingResults.NotFoundMessage(command.Id));
        var permission = ListingStatuses.IsPublishing(command.To) ? RealEstatePermissions.Publish : RealEstatePermissions.Write;
        if (!await ListingAccess.MayAsync(access, permission, listing, ct))
            return Result<ListingDetailDto>.Forbidden(ListingAccess.Refusal(permission));
        if (listing.Version != command.Version)
            return Result<ListingDetailDto>.Conflict(ListingResults.StaleMessage(command.Id, listing.Version, command.Version));

        // With review required, a draft or a listing in review goes public only through its review's decision.
        if (options.Value.ReviewRequired && listing.Status is (ListingStatus.Draft or ListingStatus.InReview) && (ListingStatuses.IsPublishing(command.To) || command.To == ListingStatus.InReview))
            return Result<ListingDetailDto>.Conflict("Listings must be reviewed: submit this one for review.");
        var from = listing.Status;
        listing.ChangeStatus(command.To, command.ClosePrice, clock.GetUtcNow(), command.HoldUntil);
        events.Publish(RealEstateEvents.ListingStatusChanged, new ListingStatusChanged(listing.Id, listing.Version, from.ToString(), listing.Status.ToString()),
            RealEstateEvents.ListingSubject(listing.Id));
        await listings.UpdateAsync(listing, ct);
        return ListingDetailDto.From(listing);
    }
}
