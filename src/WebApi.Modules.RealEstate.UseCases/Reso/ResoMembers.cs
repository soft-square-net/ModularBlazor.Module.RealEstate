using System.Text.Json.Nodes;
using soft.square.net.WebApi.Modules.RealEstate.Core.AgentAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.AgentAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Reso;

/// <summary>
/// The RESO <c>Member</c> and <c>Office</c> resources: only the agents who agreed to be listed (<see cref="AgentProfile"/>), and only their name
/// and agency. <c>MemberKey</c> is the profile's own key, never the user id; phone, email and everything else about a person are not here.
/// Like <c>Lookup</c> they read only <c>$top</c>, <c>$skip</c> and <c>$count</c>: any other system option is a 400, never ignored.
/// </summary>
public static class ResoMembers
{
    public const int DefaultTop = 100;
    public const int MaxTop = 200;

    public static readonly IReadOnlyList<(string Name, EdmKind Kind)> MemberFields =
        [("MemberKey", EdmKind.String), ("MemberFullName", EdmKind.String), ("OfficeKey", EdmKind.String), ("OfficeName", EdmKind.String), ("ModificationTimestamp", EdmKind.DateTimeOffset)];

    public static readonly IReadOnlyList<(string Name, EdmKind Kind)> OfficeFields =
        [("OfficeKey", EdmKind.String), ("OfficeName", EdmKind.String), ("ModificationTimestamp", EdmKind.DateTimeOffset)];

    /// <summary>The office key of a unit: its id as 32 digits, the same text the module uses everywhere.</summary>
    public static string OfficeKey(Guid unit) => unit.ToString("N");

    public static JsonObject Member(AgentProfile p) => new()
    {
        ["MemberKey"] = p.MemberKey.ToString(),
        ["MemberFullName"] = p.DisplayName,
        ["OfficeKey"] = p.OfficeUnitId is { } unit ? OfficeKey(unit) : null,
        ["OfficeName"] = p.OfficeName,
        ["ModificationTimestamp"] = ResoModel.Stamp(p.UpdatedAt)
    };

    public static JsonObject Office(ResoOffice o) => new()
    {
        ["OfficeKey"] = OfficeKey(o.UnitId),
        ["OfficeName"] = o.Name,
        ["ModificationTimestamp"] = ResoModel.Stamp(o.ModifiedAt)
    };

    /// <summary>Checks <c>$top</c> and <c>$skip</c> the way the other resources do; the reason in the second part when they are out of range.</summary>
    public static (int Top, int Skip, string? Error) Paging(int? top, int? skip)
    {
        if (top is < 0 or > MaxTop) return (0, 0, $"$top must be 0 to {MaxTop}.");
        if (skip is < 0 or > 100_000) return (0, 0, "$skip must be 0 to 100000.");
        return (top ?? DefaultTop, skip ?? 0, null);
    }
}

/// <summary>The agents who agreed to be listed, a page of them in a stable order.</summary>
public sealed record GetResoMembersQuery(int? Top, int? Skip, bool Count) : IQuery<Result<ResoPage>>;

public sealed class GetResoMembersHandler(IReadRepository<AgentProfile> profiles) : IQueryHandler<GetResoMembersQuery, Result<ResoPage>>
{
    public async ValueTask<Result<ResoPage>> Handle(GetResoMembersQuery request, CancellationToken ct)
    {
        var (top, skip, error) = ResoMembers.Paging(request.Top, request.Skip);
        if (error is not null) return Result<ResoPage>.Invalid(new ValidationError("query", error));
        var rows = await profiles.ListAsync(new AgentProfilesPageSpec(skip, request.Top is null ? top + 1 : top), ct);
        int? next = null;
        if (request.Top is null && rows.Count > top)
        {
            rows = rows.Take(top).ToList();
            next = skip + top;
        }
        int? count = request.Count ? await profiles.CountAsync(new AgentProfilesPageSpec(0, 0, paged: false), ct) : null;
        return new ResoPage([.. rows.Select(ResoMembers.Member)], count, next);
    }
}

/// <summary><c>Member('key')</c>: one listed agent; NotFound for an unknown key or one who withdrew.</summary>
public sealed record GetResoMemberQuery(Guid Key) : IQuery<Result<JsonObject>>;

public sealed class GetResoMemberHandler(IReadRepository<AgentProfile> profiles) : IQueryHandler<GetResoMemberQuery, Result<JsonObject>>
{
    public async ValueTask<Result<JsonObject>> Handle(GetResoMemberQuery request, CancellationToken ct)
    {
        var profile = await profiles.FirstOrDefaultAsync(new AgentProfileByKeySpec(request.Key), ct);
        return profile is null ? Result<JsonObject>.NotFound() : ResoMembers.Member(profile);
    }
}

/// <summary>The agencies the listed agents named: one per unit, in the order they first appear, with the name the latest profile gave.</summary>
public sealed record GetResoOfficesQuery(int? Top, int? Skip, bool Count) : IQuery<Result<ResoPage>>;

public sealed class GetResoOfficesHandler(IReadRepository<AgentProfile> profiles) : IQueryHandler<GetResoOfficesQuery, Result<ResoPage>>
{
    public async ValueTask<Result<ResoPage>> Handle(GetResoOfficesQuery request, CancellationToken ct)
    {
        var (top, skip, error) = ResoMembers.Paging(request.Top, request.Skip);
        if (error is not null) return Result<ResoPage>.Invalid(new ValidationError("query", error));
        var offices = await OfficesAsync(profiles, ct);
        var page = offices.Skip(skip).Take(top).Select(ResoMembers.Office).ToList();
        int? next = request.Top is null && skip + top < offices.Count ? skip + top : null;
        return new ResoPage(page, request.Count ? offices.Count : null, next);
    }

    internal static async Task<IReadOnlyList<ResoOffice>> OfficesAsync(IReadRepository<AgentProfile> profiles, CancellationToken ct) =>
        [.. (await profiles.ListAsync(new AgentProfilesWithOfficeSpec(), ct))
            .GroupBy(p => p.OfficeUnitId!.Value)
            .Select(g => g.OrderByDescending(p => p.UpdatedAt).First() is var latest
                ? new ResoOffice(g.Key, latest.OfficeName!, g.Max(p => p.UpdatedAt))
                : throw new InvalidOperationException())];
}

/// <summary><c>Office('key')</c>: one agency, by its unit id (32 digits); NotFound when no listed agent names it.</summary>
public sealed record GetResoOfficeQuery(string Key) : IQuery<Result<JsonObject>>;

public sealed class GetResoOfficeHandler(IReadRepository<AgentProfile> profiles) : IQueryHandler<GetResoOfficeQuery, Result<JsonObject>>
{
    public async ValueTask<Result<JsonObject>> Handle(GetResoOfficeQuery request, CancellationToken ct)
    {
        if (!Guid.TryParseExact(request.Key, "N", out var unit)) return Result<JsonObject>.NotFound();
        var office = (await GetResoOfficesHandler.OfficesAsync(profiles, ct)).FirstOrDefault(o => o.UnitId == unit);
        return office is null ? Result<JsonObject>.NotFound() : ResoMembers.Office(office);
    }
}

/// <summary>An agency as the feed shows it.</summary>
public sealed record ResoOffice(Guid UnitId, string Name, DateTimeOffset ModifiedAt);
