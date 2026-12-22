using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings.Lifecycle;

/// <summary>
/// Promote a listing that is on the market until <paramref name="Until"/> (at most a year ahead): it is shown first in the public search.
/// <paramref name="Sponsored"/> marks a paid promotion, which the public page labels "Sponsored". Needs <c>realestate.publish</c>.
/// </summary>
public sealed record FeatureListingCommand(int Id, int Version, DateTimeOffset Until, bool Sponsored) : ICommand<Result<ListingDetailDto>>;

/// <summary>Ends a promotion now.</summary>
public sealed record UnfeatureListingCommand(int Id, int Version) : ICommand<Result<ListingDetailDto>>;

public sealed class FeatureListingHandler(IRepository<Listing> listings, IAccessScopes access, TimeProvider clock) : ICommandHandler<FeatureListingCommand, Result<ListingDetailDto>>
{
    public async ValueTask<Result<ListingDetailDto>> Handle(FeatureListingCommand command, CancellationToken ct)
    {
        var listing = await listings.FirstOrDefaultAsync(new ListingByIdSpec(command.Id), ct);
        if (listing is null) return Result<ListingDetailDto>.NotFound(ListingResults.NotFoundMessage(command.Id));
        if (!await ListingAccess.MayAsync(access, RealEstatePermissions.Publish, listing, ct)) return Result<ListingDetailDto>.Forbidden(ListingAccess.Refusal(RealEstatePermissions.Publish));
        if (listing.Version != command.Version) return Result<ListingDetailDto>.Conflict(ListingResults.StaleMessage(command.Id, listing.Version, command.Version));
        listing.Feature(command.Until, command.Sponsored, clock.GetUtcNow());
        await listings.UpdateAsync(listing, ct);
        return ListingDetailDto.From(listing);
    }
}

public sealed class UnfeatureListingHandler(IRepository<Listing> listings, IAccessScopes access, TimeProvider clock) : ICommandHandler<UnfeatureListingCommand, Result<ListingDetailDto>>
{
    public async ValueTask<Result<ListingDetailDto>> Handle(UnfeatureListingCommand command, CancellationToken ct)
    {
        var listing = await listings.FirstOrDefaultAsync(new ListingByIdSpec(command.Id), ct);
        if (listing is null) return Result<ListingDetailDto>.NotFound(ListingResults.NotFoundMessage(command.Id));
        if (!await ListingAccess.MayAsync(access, RealEstatePermissions.Publish, listing, ct)) return Result<ListingDetailDto>.Forbidden(ListingAccess.Refusal(RealEstatePermissions.Publish));
        if (listing.Version != command.Version) return Result<ListingDetailDto>.Conflict(ListingResults.StaleMessage(command.Id, listing.Version, command.Version));
        listing.Unfeature(clock.GetUtcNow());
        await listings.UpdateAsync(listing, ct);
        return ListingDetailDto.From(listing);
    }
}
