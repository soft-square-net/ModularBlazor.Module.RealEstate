using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.LocationAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.LocationAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Locations;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings.Edit;

/// <summary>Change a listing's details. <paramref name="Version"/> is the version the caller read.</summary>
public sealed record EditListingCommand(int Id, int Version, ListingDetails Details) : ICommand<Result<ListingDetailDto>>;

/// <summary>
/// Load, check the caller's version, change through the aggregate (a new price lands in the price history), save. A
/// change that races this one between the check and the save fails on the version's concurrency token (409 from the
/// problems filter). It also publishes <see cref="RealEstateEvents.ListingChanged"/> in the same save, through the
/// outbox: it is sent once that save commits, never when it fails.
/// </summary>
public sealed class EditListingHandler(IRepository<Listing> listings, IReadRepository<Location> locations, IAccessScopes access, IIntegrationEvents events, Review.IReviewAnnouncer announcer, TimeProvider clock)
    : ICommandHandler<EditListingCommand, Result<ListingDetailDto>>
{
    public async ValueTask<Result<ListingDetailDto>> Handle(EditListingCommand command, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 } me) return Result<ListingDetailDto>.Unauthorized("Sign in first.");
        var listing = await listings.FirstOrDefaultAsync(new ListingByIdSpec(command.Id), ct);
        if (listing is null) return Result<ListingDetailDto>.NotFound(ListingResults.NotFoundMessage(command.Id));
        if (!await ListingAccess.MayAsync(access, RealEstatePermissions.Write, listing, ct))
            return Result<ListingDetailDto>.Forbidden(ListingAccess.Refusal(RealEstatePermissions.Write));
        if (listing.Version != command.Version)
            return Result<ListingDetailDto>.Conflict(ListingResults.StaleMessage(command.Id, listing.Version, command.Version));

        if (command.Details.LocationId is { } place && !await locations.AnyAsync(new LocationByIdSpec(place), ct))
            return Result<ListingDetailDto>.Invalid(new ValidationError(nameof(ListingDetails.LocationId), LocationResults.NotFoundMessage(place)));

        listing.Edit(command.Details, me, clock.GetUtcNow());
        // Edited while a review run waits: tell it, so the reviewer is asked about what is there now.
        if (listing.ReviewLive) announcer.Announce(listing, Review.ReviewWorkflow.Resubmitted);
        events.Publish(RealEstateEvents.ListingChanged, new ListingChanged(listing.Id, listing.Version, listing.Title), RealEstateEvents.ListingSubject(listing.Id));
        await listings.UpdateAsync(listing, ct);
        return ListingDetailDto.From(listing);
    }
}
