using System.Linq.Expressions;
using System.Text.Json.Nodes;
using soft.square.net.WebApi.Modules.RealEstate.Core.AgentAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.AgentAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Reso;

/// <summary>A page of <c>Property</c> records as RESO writes them; <see cref="NextSkip"/> is set when the server cut the page and there is more.</summary>
public sealed record ResoPage(IReadOnlyList<JsonObject> Items, int? Count, int? NextSkip);

public static class ResoWriter
{
    /// <summary>One listing as a RESO <c>Property</c> record: the selected fields (all when none), and its media when expanded.</summary>
    public static JsonObject Property(Listing l, ResoQuery q, IReadOnlyDictionary<string, AgentProfile>? agents = null)
    {
        var record = new JsonObject();
        AgentProfile? agent = null;
        if (agents is not null) agents.TryGetValue(l.ListAgentKey, out agent);
        foreach (var field in q.Select ?? ResoModel.Property)
            record[field.Name] = field.ReadAgent is { } fromAgent ? (agent is null ? null : fromAgent(agent)) : field.Read(l);
        if (q.ExpandMedia) record["Media"] = ResoModel.MediaOf(l);
        return record;
    }

    /// <summary>The profiles of the agents of these listings who agreed to be listed, by user id; empty when no selected field needs them.</summary>
    public static async Task<IReadOnlyDictionary<string, AgentProfile>> AgentsAsync(IReadRepository<AgentProfile> profiles, ResoQuery q, IEnumerable<Listing> rows, CancellationToken ct)
    {
        if (!(q.Select ?? ResoModel.Property).Any(f => f.ReadAgent is not null)) return new Dictionary<string, AgentProfile>();
        var users = rows.Select(l => l.ListAgentKey).Where(u => u.Length > 0).Distinct().ToList();
        if (users.Count == 0) return new Dictionary<string, AgentProfile>();
        return (await profiles.ListAsync(new AgentProfilesByUsersSpec(users), ct)).ToDictionary(p => p.UserId);
    }

    /// <summary>Fills in the user ids behind the agents and agencies a filter names, before the query runs.</summary>
    public static async Task ResolveAgentRefsAsync(IReadRepository<AgentProfile> profiles, ResoQuery q, CancellationToken ct)
    {
        foreach (var reference in q.AgentRefs ?? [])
            reference.UserIds = reference.Office
                ? [.. (await profiles.ListAsync(new AgentProfilesByOfficeSpec(reference.Key), ct)).Select(p => p.UserId)]
                : (await profiles.FirstOrDefaultAsync(new AgentProfileByKeySpec(reference.Key), ct)) is { } profile ? [profile.UserId] : [];
    }

    public static (Expression<Func<Listing, object?>> Key, bool Descending) Key(ResoOrder o)
    {
        var p = Expression.Parameter(typeof(Listing), "l");
        return (Expression.Lambda<Func<Listing, object?>>(Expression.Convert(Expression.Property(p, o.Field.Member), typeof(object)), p), o.Descending);
    }
}

/// <summary>
/// <c>GET Property</c>: the listings on the market, read-only. Without <c>$top</c> a page is at most <see cref="ResoQueryReader.DefaultTop"/>
/// and the answer says where the next one starts. A query this API cannot read is Invalid (an OData error to the caller), never ignored.
/// </summary>
public sealed record GetResoPropertiesQuery(ResoOptions Options) : IQuery<Result<ResoPage>>;

public sealed class GetResoPropertiesHandler(IReadRepository<Listing> listings, IReadRepository<AgentProfile> profiles) : IQueryHandler<GetResoPropertiesQuery, Result<ResoPage>>
{
    public async ValueTask<Result<ResoPage>> Handle(GetResoPropertiesQuery request, CancellationToken ct)
    {
        ResoQuery q;
        try { q = ResoQueryReader.Read(request.Options); }
        catch (ResoQueryException e) { return Result<ResoPage>.Invalid(new ValidationError("query", e.Message)); }

        await ResoWriter.ResolveAgentRefsAsync(profiles, q, ct);
        var serverPaged = request.Options.Top is null;
        var take = serverPaged ? q.Top + 1 : q.Top;
        var order = q.OrderBy.Select(ResoWriter.Key).ToList();
        var rows = await listings.ListAsync(new ResoPropertiesSpec(q.Filter, order, q.Skip, take, q.ExpandMedia), ct);
        int? next = null;
        if (serverPaged && rows.Count > q.Top)
        {
            rows = rows.Take(q.Top).ToList();
            next = q.Skip + q.Top;
        }
        int? count = q.Count ? await listings.CountAsync(new ResoPropertiesSpec(q.Filter, [], 0, 0, false, paged: false), ct) : null;
        var agents = await ResoWriter.AgentsAsync(profiles, q, rows, ct);
        return new ResoPage([.. rows.Select(l => ResoWriter.Property(l, q, agents))], count, next);
    }
}

/// <summary><c>GET Property('key')</c>: one listing on the market; NotFound for a draft, a sold one or an unknown key.</summary>
public sealed record GetResoPropertyQuery(Guid Key, string? Select, string? Expand) : IQuery<Result<JsonObject>>;

public sealed class GetResoPropertyHandler(IReadRepository<Listing> listings, IReadRepository<AgentProfile> profiles) : IQueryHandler<GetResoPropertyQuery, Result<JsonObject>>
{
    public async ValueTask<Result<JsonObject>> Handle(GetResoPropertyQuery request, CancellationToken ct)
    {
        ResoQuery q;
        try { q = ResoQueryReader.Read(new ResoOptions(Select: request.Select, Expand: request.Expand)); }
        catch (ResoQueryException e) { return Result<JsonObject>.Invalid(new ValidationError("query", e.Message)); }
        var listing = await listings.FirstOrDefaultAsync(new ResoPropertyByKeySpec(request.Key, q.ExpandMedia), ct);
        if (listing is null) return Result<JsonObject>.NotFound();
        return ResoWriter.Property(listing, q, await ResoWriter.AgentsAsync(profiles, q, [listing], ct));
    }
}
