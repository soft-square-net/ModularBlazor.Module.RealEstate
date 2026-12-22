using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.LocationAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.LocationAggregate.Specifications;

using soft.square.net.WebApi.Modules.RealEstate.UseCases.Locations;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings.Create;

/// <summary>Write a new draft listing; the caller becomes its agent.</summary>
public sealed record CreateListingCommand(ListingDetails Details) : ICommand<Result<ListingDetailDto>>;

public sealed class CreateListingHandler(IRepository<Listing> listings, IReadRepository<Location> locations, IAccessScopes access, TimeProvider clock)
    : ICommandHandler<CreateListingCommand, Result<ListingDetailDto>>
{
    public async ValueTask<Result<ListingDetailDto>> Handle(CreateListingCommand command, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 } me) return Result<ListingDetailDto>.Unauthorized("Sign in first.");

        if (command.Details.LocationId is { } place && !await locations.AnyAsync(new LocationByIdSpec(place), ct))
            return Result<ListingDetailDto>.Invalid(new ValidationError(nameof(ListingDetails.LocationId), LocationResults.NotFoundMessage(place)));

        var listing = await listings.AddAsync(Listing.Create(me, command.Details, clock.GetUtcNow()), ct);
        return ListingDetailDto.From(listing);
    }
}
