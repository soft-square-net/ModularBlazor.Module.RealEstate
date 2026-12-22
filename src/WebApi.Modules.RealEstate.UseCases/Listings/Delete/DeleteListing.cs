using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings.Delete;

/// <summary>Delete a draft listing. <paramref name="Version"/> is the version the caller read, so a changed listing is not deleted unseen.</summary>
public sealed record DeleteListingCommand(int Id, int Version) : ICommand<Result>;

public sealed class DeleteListingHandler(IRepository<Listing> listings, IAccessScopes access) : ICommandHandler<DeleteListingCommand, Result>
{
    public async ValueTask<Result> Handle(DeleteListingCommand command, CancellationToken ct)
    {
        var listing = await listings.FirstOrDefaultAsync(new ListingByIdSpec(command.Id), ct);
        if (listing is null) return Result.NotFound(ListingResults.NotFoundMessage(command.Id));
        if (!await ListingAccess.MayAsync(access, RealEstatePermissions.Write, listing, ct)) return Result.Forbidden(ListingAccess.Refusal(RealEstatePermissions.Write));
        if (listing.Version != command.Version) return Result.Conflict(ListingResults.StaleMessage(command.Id, listing.Version, command.Version));

        listing.EnsureDeletable();
        await listings.DeleteAsync(listing, ct);
        return Result.NoContent();
    }
}
