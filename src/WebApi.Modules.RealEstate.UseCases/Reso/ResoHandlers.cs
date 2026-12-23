using System.Linq.Expressions;
using System.Text.Json.Nodes;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Reso;

/// <summary>A page of <c>Property</c> records as RESO writes them; <see cref="NextSkip"/> is set when the server cut the page and there is more.</summary>
public sealed record ResoPage(IReadOnlyList<JsonObject> Items, int? Count, int? NextSkip);

public static class ResoWriter
{
    /// <summary>One listing as a RESO <c>Property</c> record: the selected fields (all when none), and its media when expanded.</summary>
    public static JsonObject Property(Listing l, ResoQuery q)
    {
        var record = new JsonObject();
        foreach (var field in q.Select ?? ResoModel.Property) record[field.Name] = field.Read(l);
        if (q.ExpandMedia) record["Media"] = ResoModel.MediaOf(l);
        return record;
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

public sealed class GetResoPropertiesHandler(IReadRepository<Listing> listings) : IQueryHandler<GetResoPropertiesQuery, Result<ResoPage>>
{
    public async ValueTask<Result<ResoPage>> Handle(GetResoPropertiesQuery request, CancellationToken ct)
    {
        ResoQuery q;
        try { q = ResoQueryReader.Read(request.Options); }
        catch (ResoQueryException e) { return Result<ResoPage>.Invalid(new ValidationError("query", e.Message)); }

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
        return new ResoPage([.. rows.Select(l => ResoWriter.Property(l, q))], count, next);
    }
}

/// <summary><c>GET Property('key')</c>: one listing on the market; NotFound for a draft, a sold one or an unknown key.</summary>
public sealed record GetResoPropertyQuery(Guid Key, string? Select, string? Expand) : IQuery<Result<JsonObject>>;

public sealed class GetResoPropertyHandler(IReadRepository<Listing> listings) : IQueryHandler<GetResoPropertyQuery, Result<JsonObject>>
{
    public async ValueTask<Result<JsonObject>> Handle(GetResoPropertyQuery request, CancellationToken ct)
    {
        ResoQuery q;
        try { q = ResoQueryReader.Read(new ResoOptions(Select: request.Select, Expand: request.Expand)); }
        catch (ResoQueryException e) { return Result<JsonObject>.Invalid(new ValidationError("query", e.Message)); }
        var listing = await listings.FirstOrDefaultAsync(new ResoPropertyByKeySpec(request.Key, q.ExpandMedia), ct);
        return listing is null ? Result<JsonObject>.NotFound() : ResoWriter.Property(listing, q);
    }
}
