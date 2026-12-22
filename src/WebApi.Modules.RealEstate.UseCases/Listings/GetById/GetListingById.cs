using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings.GetById;

public sealed record GetListingByIdQuery(int Id) : IQuery<Result<ListingDetailDto>>;

public sealed class GetListingByIdHandler(IReadRepository<Listing> listings, IAccessScopes access) : IQueryHandler<GetListingByIdQuery, Result<ListingDetailDto>>
{
    public async ValueTask<Result<ListingDetailDto>> Handle(GetListingByIdQuery query, CancellationToken ct)
    {
        // A listing the caller may not read is "not found": its existence is not revealed.
        if (await listings.FirstOrDefaultAsync(new ListingReadByIdSpec(query.Id), ct) is { } listing
            && await ListingAccess.MayAsync(access, RealEstatePermissions.Read, listing, ct))
            return ListingDetailDto.From(listing);
        return Result<ListingDetailDto>.NotFound(ListingResults.NotFoundMessage(query.Id));
    }
}
