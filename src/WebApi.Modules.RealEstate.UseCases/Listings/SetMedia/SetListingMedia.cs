using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;
using soft.square.net.WebApi.Contracts.Messaging;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings.SetMedia;

/// <summary>Replace a listing's media (photos, floor plans, brochures, tours). <paramref name="Version"/> is the version the caller read.</summary>
public sealed record SetListingMediaCommand(int Id, int Version, IReadOnlyList<MediaInput> Items) : ICommand<Result<ListingDetailDto>>;

public sealed class SetListingMediaHandler(IRepository<Listing> listings, IAccessScopes access, IIntegrationEvents events, TimeProvider clock)
    : ICommandHandler<SetListingMediaCommand, Result<ListingDetailDto>>
{
    public async ValueTask<Result<ListingDetailDto>> Handle(SetListingMediaCommand command, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 }) return Result<ListingDetailDto>.Unauthorized("Sign in first.");
        var listing = await listings.FirstOrDefaultAsync(new ListingByIdSpec(command.Id), ct);
        if (listing is null) return Result<ListingDetailDto>.NotFound(ListingResults.NotFoundMessage(command.Id));
        if (!await ListingAccess.MayAsync(access, RealEstatePermissions.Write, listing, ct))
            return Result<ListingDetailDto>.Forbidden(ListingAccess.Refusal(RealEstatePermissions.Write));
        if (listing.Version != command.Version)
            return Result<ListingDetailDto>.Conflict(ListingResults.StaleMessage(command.Id, listing.Version, command.Version));

        listing.SetMedia(command.Items, clock.GetUtcNow());
        events.Publish(RealEstateEvents.ListingChanged, new ListingChanged(listing.Id, listing.Version, listing.Title), RealEstateEvents.ListingSubject(listing.Id));
        await listings.UpdateAsync(listing, ct);
        return ListingDetailDto.From(listing);
    }
}
