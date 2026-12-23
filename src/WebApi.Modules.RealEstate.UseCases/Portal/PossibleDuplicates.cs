using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Portal;

/// <summary>One listing of a possible-duplicate group, as the staff page shows it.</summary>
public sealed record DuplicateEntry(int Id, Guid ListingKey, string Title, string Agency, decimal? Price, string Currency, decimal? Area, string? City,
    decimal? Latitude, decimal? Longitude, bool Hidden, string? HiddenNote, int Version);

/// <summary>Listings of different agencies that look like the same property. Nothing is merged or hidden by finding them.</summary>
public sealed record DuplicateGroup(IReadOnlyList<DuplicateEntry> Items);

/// <summary>
/// A heuristic, not a fact: two listings of <b>different agencies</b> are possible duplicates when they have the same purpose, property type and city (compared
/// without case), a living area within 3% of each other, a price within 5% (same currency), and, when both have coordinates, lie within 100 m of each other.
/// A listing with no area or no price is never matched (too little to go on). Matches are chained into groups (A~B and B~C give one group of three).
/// </summary>
public static class DuplicateFinder
{
    public const double AreaTolerance = 0.03;
    public const double PriceTolerance = 0.05;
    public const double MaxMetres = 100;

    /// <summary>The groups of possible duplicates among <paramref name="listings"/>, biggest first, listings inside a group by id.</summary>
    public static IReadOnlyList<DuplicateGroup> Find(IEnumerable<Listing> listings)
    {
        var all = listings.Where(l => l.SourceName is not null && l.LivingArea is > 0 && l.ListPrice is > 0 && !string.IsNullOrWhiteSpace(l.City)).OrderBy(l => l.Id).ToList();
        var parent = Enumerable.Range(0, all.Count).ToArray();
        int Root(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
        var linked = new bool[all.Count];

        foreach (var bucket in all.Select((l, i) => (l, i)).GroupBy(x => (x.l.Purpose, Type: x.l.PropertyType.ToUpperInvariant(), City: x.l.City!.Trim().ToUpperInvariant(), x.l.Currency)))
        {
            var items = bucket.ToList();
            for (var a = 0; a < items.Count; a++)
                for (var b = a + 1; b < items.Count; b++)
                    if (Similar(items[a].l, items[b].l))
                    {
                        parent[Root(items[a].i)] = Root(items[b].i);
                        linked[items[a].i] = linked[items[b].i] = true;
                    }
        }

        return all.Select((l, i) => (l, i)).Where(x => linked[x.i]).GroupBy(x => Root(x.i))
            .Select(g => new DuplicateGroup([.. g.Select(x => Entry(x.l))]))
            .OrderByDescending(g => g.Items.Count).ThenBy(g => g.Items[0].Id).ToList();
    }

    public static bool Similar(Listing a, Listing b)
    {
        if (a.SourceName == b.SourceName) return false; // the same agency's own two flats are not duplicates of each other
        if (!Within((double)a.LivingArea!.Value, (double)b.LivingArea!.Value, AreaTolerance)) return false;
        if (!Within((double)a.ListPrice!.Value, (double)b.ListPrice!.Value, PriceTolerance)) return false;
        if (a.Latitude is { } la && a.Longitude is { } lo && b.Latitude is { } lb && b.Longitude is { } lp)
            return Metres((double)la, (double)lo, (double)lb, (double)lp) <= MaxMetres;
        return true;
    }

    private static bool Within(double x, double y, double tolerance) => Math.Abs(x - y) <= tolerance * Math.Max(x, y);

    /// <summary>Distance on the ground (haversine), in metres.</summary>
    public static double Metres(double lat1, double lon1, double lat2, double lon2)
    {
        const double r = 6_371_000;
        static double Rad(double d) => d * Math.PI / 180;
        var dLat = Rad(lat2 - lat1);
        var dLon = Rad(lon2 - lon1);
        var h = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) + Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * r * Math.Asin(Math.Min(1, Math.Sqrt(h)));
    }

    internal static DuplicateEntry Entry(Listing l) => new(l.Id, l.ListingKey, l.Title, l.SourceName?.StartsWith("agency:", StringComparison.Ordinal) == true ? l.SourceName[7..] : l.SourceName ?? "",
        l.ListPrice, l.Currency, l.LivingArea, l.City, l.Latitude, l.Longitude, l.PortalHiddenAt is not null, l.PortalHiddenNote, l.Version);
}

/// <summary>The possible-duplicate groups among the agencies' on-market listings (at most 5000 are compared).</summary>
public sealed record ListPossibleDuplicatesQuery : IQuery<Result<IReadOnlyList<DuplicateGroup>>>;

public sealed class ListPossibleDuplicatesHandler(IReadRepository<Listing> listings) : IQueryHandler<ListPossibleDuplicatesQuery, Result<IReadOnlyList<DuplicateGroup>>>
{
    public const int Compared = 5000;

    public async ValueTask<Result<IReadOnlyList<DuplicateGroup>>> Handle(ListPossibleDuplicatesQuery query, CancellationToken ct) =>
        Result<IReadOnlyList<DuplicateGroup>>.Success(DuplicateFinder.Find(await listings.ListAsync(new AgencyListingsOnMarketSpec(Compared), ct)));
}

/// <summary>Hide an imported listing on the portal (or show it again), at the version the caller read. The source is not touched and the importer leaves the flag alone.</summary>
public sealed record SetListingPortalHiddenCommand(int Id, int Version, bool Hidden, string? Note) : ICommand<Result<DuplicateEntry>>;

public sealed class SetListingPortalHiddenHandler(IRepository<Listing> listings, TimeProvider clock) : ICommandHandler<SetListingPortalHiddenCommand, Result<DuplicateEntry>>
{
    public async ValueTask<Result<DuplicateEntry>> Handle(SetListingPortalHiddenCommand command, CancellationToken ct)
    {
        var listing = await listings.FirstOrDefaultAsync(new ListingByIdSpec(command.Id), ct);
        if (listing is null) return Result<DuplicateEntry>.NotFound($"Listing {command.Id} was not found.");
        if (listing.Version != command.Version) return Result<DuplicateEntry>.Conflict($"Listing {command.Id} changed; reload it and try again.");
        if (listing.Origin != ListingOrigin.Imported) return Result<DuplicateEntry>.Invalid(new ValidationError(nameof(command.Id), "Only an imported listing is hidden by the portal."));
        try { if (listing.SetPortalHidden(command.Hidden, command.Note, clock.GetUtcNow())) await listings.UpdateAsync(listing, ct); }
        catch (DomainException e) { return Result<DuplicateEntry>.Invalid(new ValidationError(nameof(command.Note), e.Message)); }
        return DuplicateFinder.Entry(listing);
    }
}
