using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.Core.OpenHouseAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.OpenHouseAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.OpenHouses;

public sealed record OpenHouseDto(int Id, int ListingId, Guid OpenHouseKey, DateTimeOffset StartsAt, DateTimeOffset EndsAt, string? Remarks)
{
    public static OpenHouseDto From(OpenHouse o) => new(o.Id, o.ListingId, o.OpenHouseKey, o.StartsAt, o.EndsAt, o.Remarks);
}

/// <summary>A listing's open houses, soonest first (for staff who may read the listing).</summary>
public sealed record ListOpenHousesQuery(int ListingId) : IQuery<Result<IReadOnlyList<OpenHouseDto>>>;

public sealed class ListOpenHousesHandler(IReadRepository<Listing> listings, IReadRepository<OpenHouse> houses, IAccessScopes access)
    : IQueryHandler<ListOpenHousesQuery, Result<IReadOnlyList<OpenHouseDto>>>
{
    public async ValueTask<Result<IReadOnlyList<OpenHouseDto>>> Handle(ListOpenHousesQuery query, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 }) return Result<IReadOnlyList<OpenHouseDto>>.Unauthorized("Sign in first.");
        var listing = await listings.FirstOrDefaultAsync(new ListingReadByIdSpec(query.ListingId), ct);
        if (listing is null) return Result<IReadOnlyList<OpenHouseDto>>.NotFound(ListingResults.NotFoundMessage(query.ListingId));
        if (!await ListingAccess.MayAsync(access, RealEstatePermissions.Read, listing, ct))
            return Result<IReadOnlyList<OpenHouseDto>>.Forbidden(ListingAccess.Refusal(RealEstatePermissions.Read));
        return Result<IReadOnlyList<OpenHouseDto>>.Success([.. (await houses.ListAsync(new OpenHousesOfListingSpec(query.ListingId), ct)).Select(OpenHouseDto.From)]);
    }
}

/// <summary>Add an open house to a listing (the caller may change it): when it starts and ends, and a short note for visitors.</summary>
public sealed record AddOpenHouseCommand(int ListingId, DateTimeOffset StartsAt, DateTimeOffset EndsAt, string? Remarks) : ICommand<Result<OpenHouseDto>>;

public sealed class AddOpenHouseHandler(IReadRepository<Listing> listings, IRepository<OpenHouse> houses, IAccessScopes access, TimeProvider clock)
    : ICommandHandler<AddOpenHouseCommand, Result<OpenHouseDto>>
{
    public async ValueTask<Result<OpenHouseDto>> Handle(AddOpenHouseCommand command, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 }) return Result<OpenHouseDto>.Unauthorized("Sign in first.");
        var listing = await listings.FirstOrDefaultAsync(new ListingReadByIdSpec(command.ListingId), ct);
        if (listing is null) return Result<OpenHouseDto>.NotFound(ListingResults.NotFoundMessage(command.ListingId));
        if (!await ListingAccess.MayAsync(access, RealEstatePermissions.Write, listing, ct))
            return Result<OpenHouseDto>.Forbidden(ListingAccess.Refusal(RealEstatePermissions.Write));
        if (await houses.CountAsync(new OpenHousesOfListingSpec(command.ListingId), ct) >= OpenHouse.MaxPerListing)
            return Result<OpenHouseDto>.Conflict($"A listing has at most {OpenHouse.MaxPerListing} open houses; delete old ones first.");

        var house = OpenHouse.Create(command.ListingId, command.StartsAt, command.EndsAt, command.Remarks, clock.GetUtcNow());
        await houses.AddAsync(house, ct);
        return OpenHouseDto.From(house);
    }
}

/// <summary>Delete one open house of a listing (the caller may change the listing). Quiet when it is already gone.</summary>
public sealed record DeleteOpenHouseCommand(int ListingId, int Id) : ICommand<Result>;

public sealed class DeleteOpenHouseHandler(IReadRepository<Listing> listings, IRepository<OpenHouse> houses, IAccessScopes access) : ICommandHandler<DeleteOpenHouseCommand, Result>
{
    public async ValueTask<Result> Handle(DeleteOpenHouseCommand command, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 }) return Result.Unauthorized("Sign in first.");
        var listing = await listings.FirstOrDefaultAsync(new ListingReadByIdSpec(command.ListingId), ct);
        if (listing is null) return Result.NotFound(ListingResults.NotFoundMessage(command.ListingId));
        if (!await ListingAccess.MayAsync(access, RealEstatePermissions.Write, listing, ct))
            return Result.Forbidden(ListingAccess.Refusal(RealEstatePermissions.Write));
        if (await houses.FirstOrDefaultAsync(new OpenHouseOfListingSpec(command.ListingId, command.Id), ct) is { } house) await houses.DeleteAsync(house, ct);
        return Result.Success();
    }
}
