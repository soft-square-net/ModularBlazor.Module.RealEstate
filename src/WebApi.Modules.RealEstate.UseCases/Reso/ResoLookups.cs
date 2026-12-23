using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Reso;

/// <summary>One RESO <c>Lookup</c> record: a value of an enumerated field. <c>LookupKey</c> is <c>{LookupName}:{LookupValue}</c>.</summary>
public sealed record ResoLookup(string LookupName, string LookupValue)
{
    public string LookupKey => $"{LookupName}:{LookupValue}";
}

/// <summary>
/// The enumerations of the <c>Property</c> and <c>Media</c> fields that have a fixed set of values (<c>StandardStatus</c>, <c>X_Purpose</c>,
/// <c>LivingAreaUnits</c>, <c>MediaCategory</c>), as RESO's <c>Lookup</c> resource lists them. <c>PropertyType</c> and <c>PropertySubType</c>
/// are free text in this module, so they have no lookups. The values are a fact of the code, the same for every tenant.
/// Only <c>$filter=LookupName eq '…'</c>, <c>$top</c>, <c>$skip</c> and <c>$count</c> are read here: anything else is a 400, never ignored.
/// </summary>
public static class ResoLookups
{
    public const int DefaultTop = 200;
    public const int MaxTop = 500;

    private static readonly Regex NameFilter = new(@"^\s*LookupName\s+eq\s+'(?<n>[A-Za-z0-9_]{1,60})'\s*$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static IReadOnlyList<ResoLookup> All { get; } =
    [
        .. Enum.GetValues<ListingStatus>().Where(s => s is not (ListingStatus.Draft or ListingStatus.InReview))
            .Select(s => new ResoLookup("StandardStatus", ResoModel.StatusText(s))),
        new("X_Purpose", "Sale"), new("X_Purpose", "Rent"),
        new("LivingAreaUnits", "Square Meters"),
        .. Enum.GetValues<MediaKind>().Select(ResoModel.MediaCategory).Distinct().Select(v => new ResoLookup("MediaCategory", v))
    ];

    public static JsonObject Write(ResoLookup l) => new()
    {
        ["LookupKey"] = l.LookupKey,
        ["LookupName"] = l.LookupName,
        ["LookupValue"] = l.LookupValue,
        ["StandardLookupValue"] = l.LookupValue
    };

    /// <summary>Answers a <c>Lookup</c> query, or the reason it cannot be read (an OData 400).</summary>
    public static (ResoPage? Page, string? Error) Query(string? filter, int? top, int? skip, bool count)
    {
        IEnumerable<ResoLookup> rows = All;
        if (!string.IsNullOrWhiteSpace(filter))
        {
            var m = NameFilter.Match(filter);
            if (!m.Success) return (null, "Lookup reads only $filter=LookupName eq '<name>'.");
            rows = rows.Where(l => l.LookupName == m.Groups["n"].Value);
        }
        if (top is < 0 or > MaxTop) return (null, $"$top must be 0 to {MaxTop}.");
        if (skip is < 0 or > 100_000) return (null, "$skip must be 0 to 100000.");
        var list = rows.ToList();
        var take = top ?? DefaultTop;
        var from = skip ?? 0;
        var page = list.Skip(from).Take(take).Select(Write).ToList();
        int? next = top is null && from + take < list.Count ? from + take : null;
        return (new ResoPage(page, count ? list.Count : null, next), null);
    }
}
