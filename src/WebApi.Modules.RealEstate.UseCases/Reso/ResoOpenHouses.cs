using System.Text.Json.Nodes;
using soft.square.net.WebApi.Modules.RealEstate.Core.OpenHouseAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.OpenHouseAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Reso;

/// <summary>
/// The RESO <c>OpenHouse</c> resource: events that are not over yet, of listings on the market (<c>ListingKey</c> is the listing's public key). Like
/// <c>Member</c> it reads only <c>$top</c>, <c>$skip</c> and <c>$count</c>. A draft, sold or withdrawn listing's events are not shown.
/// </summary>
public static class ResoOpenHouses
{
    public static readonly IReadOnlyList<(string Name, EdmKind Kind)> Fields =
    [
        ("OpenHouseKey", EdmKind.String), ("ListingKey", EdmKind.String), ("OpenHouseStartTime", EdmKind.DateTimeOffset),
        ("OpenHouseEndTime", EdmKind.DateTimeOffset), ("OpenHouseRemarks", EdmKind.String), ("ModificationTimestamp", EdmKind.DateTimeOffset)
    ];

    public static JsonObject Write(OpenHouse o) => new()
    {
        ["OpenHouseKey"] = o.OpenHouseKey.ToString(),
        ["ListingKey"] = o.Listing?.ListingKey.ToString(),
        ["OpenHouseStartTime"] = ResoModel.Stamp(o.StartsAt),
        ["OpenHouseEndTime"] = ResoModel.Stamp(o.EndsAt),
        ["OpenHouseRemarks"] = o.Remarks,
        ["ModificationTimestamp"] = ResoModel.Stamp(o.UpdatedAt)
    };
}

public sealed record GetResoOpenHousesQuery(int? Top, int? Skip, bool Count) : IQuery<Result<ResoPage>>;

public sealed class GetResoOpenHousesHandler(IReadRepository<OpenHouse> houses, TimeProvider clock) : IQueryHandler<GetResoOpenHousesQuery, Result<ResoPage>>
{
    public async ValueTask<Result<ResoPage>> Handle(GetResoOpenHousesQuery request, CancellationToken ct)
    {
        var (top, skip, error) = ResoMembers.Paging(request.Top, request.Skip);
        if (error is not null) return Result<ResoPage>.Invalid(new ValidationError("query", error));
        var now = clock.GetUtcNow();
        var rows = await houses.ListAsync(new ResoOpenHousesSpec(now, skip, request.Top is null ? top + 1 : top), ct);
        int? next = null;
        if (request.Top is null && rows.Count > top)
        {
            rows = rows.Take(top).ToList();
            next = skip + top;
        }
        int? count = request.Count ? await houses.CountAsync(new ResoOpenHousesSpec(now, 0, 0, paged: false), ct) : null;
        return new ResoPage([.. rows.Select(ResoOpenHouses.Write)], count, next);
    }
}

public sealed record GetResoOpenHouseQuery(Guid Key) : IQuery<Result<JsonObject>>;

public sealed class GetResoOpenHouseHandler(IReadRepository<OpenHouse> houses, TimeProvider clock) : IQueryHandler<GetResoOpenHouseQuery, Result<JsonObject>>
{
    public async ValueTask<Result<JsonObject>> Handle(GetResoOpenHouseQuery request, CancellationToken ct)
    {
        var house = await houses.FirstOrDefaultAsync(new ResoOpenHouseByKeySpec(request.Key, clock.GetUtcNow()), ct);
        return house is null ? Result<JsonObject>.NotFound() : ResoOpenHouses.Write(house);
    }
}
