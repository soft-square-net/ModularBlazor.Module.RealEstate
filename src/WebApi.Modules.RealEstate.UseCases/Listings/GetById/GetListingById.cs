using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings.GetById;

public sealed record GetListingByIdQuery(int Id) : IQuery<Result<ListingDetailDto>>;

public sealed class GetListingByIdHandler(IReadRepository<Listing> listings) : IQueryHandler<GetListingByIdQuery, Result<ListingDetailDto>>
{
    public async ValueTask<Result<ListingDetailDto>> Handle(GetListingByIdQuery query, CancellationToken ct) =>
        await listings.FirstOrDefaultAsync(new ListingReadByIdSpec(query.Id), ct) is { } listing
            ? ListingDetailDto.From(listing)
            : Result<ListingDetailDto>.NotFound(ListingResults.NotFoundMessage(query.Id));
}
