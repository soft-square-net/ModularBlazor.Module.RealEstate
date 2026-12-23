using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings.SetUnit;

/// <summary>
/// Put a listing in an Organization unit (<paramref name="UnitPath"/> is <c>/{root}/.../{unit}</c>, 32-digit ids, ending with
/// <paramref name="UnitId"/>), or take it out (both null). Rights granted on the unit and its ancestors then cover the listing.
/// It needs <c>realestate.publish</c> on the listing now, and on the new unit too: you cannot hand a listing to a unit you
/// have no say over.
/// </summary>
public sealed record SetListingUnitCommand(int Id, int Version, Guid? UnitId, string? UnitPath) : ICommand<Result<ListingDetailDto>>;

public sealed class SetListingUnitHandler(IRepository<Listing> listings, IRepository<Lead> leads, IAccessScopes access, IIntegrationEvents events, TimeProvider clock)
    : ICommandHandler<SetListingUnitCommand, Result<ListingDetailDto>>
{
    public async ValueTask<Result<ListingDetailDto>> Handle(SetListingUnitCommand command, CancellationToken ct)
    {
        var listing = await listings.FirstOrDefaultAsync(new ListingByIdSpec(command.Id), ct);
        if (listing is null) return Result<ListingDetailDto>.NotFound(ListingResults.NotFoundMessage(command.Id));
        if (!await ListingAccess.MayAsync(access, RealEstatePermissions.Publish, listing, ct))
            return Result<ListingDetailDto>.Forbidden(ListingAccess.Refusal(RealEstatePermissions.Publish));
        if (listing.Version != command.Version)
            return Result<ListingDetailDto>.Conflict(ListingResults.StaleMessage(command.Id, listing.Version, command.Version));

        var scopes = UnitPathRules.Scopes(command.UnitPath);
        if (command.UnitId is not null && !await access.HasPermissionAsync(RealEstatePermissions.Publish, scopes, ct))
            return Result<ListingDetailDto>.Forbidden("You may not give a listing to a unit you hold no publishing right on.");

        listing.SetUnit(command.UnitId, command.UnitPath, clock.GetUtcNow());
        // The leads about this listing follow its unit (a grant on the unit covers them); saved with the listing.
        foreach (var lead in await leads.ListAsync(new LeadsOfListingSpec(listing.Id), ct)) lead.SetUnitPath(listing.UnitPath);
        events.Publish(RealEstateEvents.ListingChanged, new ListingChanged(listing.Id, listing.Version, listing.Title), RealEstateEvents.ListingSubject(listing.Id));
        await listings.UpdateAsync(listing, ct);
        return ListingDetailDto.From(listing);
    }
}
