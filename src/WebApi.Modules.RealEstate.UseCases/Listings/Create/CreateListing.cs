using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings.Create;

/// <summary>Write a new draft listing; the caller becomes its agent.</summary>
public sealed record CreateListingCommand(ListingDetails Details) : ICommand<Result<ListingDetailDto>>;

public sealed class CreateListingHandler(IRepository<Listing> listings, IAccessScopes access, TimeProvider clock)
    : ICommandHandler<CreateListingCommand, Result<ListingDetailDto>>
{
    public async ValueTask<Result<ListingDetailDto>> Handle(CreateListingCommand command, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 } me) return Result<ListingDetailDto>.Unauthorized("Sign in first.");

        var listing = await listings.AddAsync(Listing.Create(me, command.Details, clock.GetUtcNow()), ct);
        return ListingDetailDto.From(listing);
    }
}
