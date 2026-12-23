using System.Globalization;
using System.Reflection;
using System.Text.Json.Nodes;
using soft.square.net.WebApi.Modules.RealEstate.Core.AgentAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Reso;

/// <summary>The OData (EDM) type a RESO field is declared with in <c>$metadata</c>.</summary>
public enum EdmKind { String, Int32, Decimal, Double, Boolean, DateTimeOffset }

/// <summary>
/// One field of the RESO <c>Property</c> resource: its Data Dictionary name, its EDM type, the <see cref="Listing"/> member it comes from,
/// and how to write it. Only the fields in <see cref="ResoModel.Property"/> can be selected, filtered or ordered: nothing else of a listing
/// (owner, agent, leads, price history, unit) is ever reachable through this endpoint.
/// </summary>
public sealed class ResoField
{
    internal ResoField(string name, EdmKind kind, string member, Func<Listing, JsonNode?> read, bool queryable = true, Func<AgentProfile, JsonNode?>? readAgent = null)
    {
        ReadAgent = readAgent;
        Queryable = queryable;
        Name = name;
        Kind = kind;
        Member = member;
        Read = read;
        ClrType = typeof(Listing).GetProperty(member, BindingFlags.Public | BindingFlags.Instance)?.PropertyType
                  ?? throw new InvalidOperationException($"Listing has no {member}.");
    }

    public string Name { get; }
    /// <summary>False for a field that is worked out from another one (it is written, but cannot be filtered or ordered).</summary>
    public bool Queryable { get; }
    public EdmKind Kind { get; }
    /// <summary>The <see cref="Listing"/> property a filter or an ordering is built on.</summary>
    public string Member { get; }
    public Type ClrType { get; }
    public Func<Listing, JsonNode?> Read { get; }
    /// <summary>Set for a field that comes from the listing's agent (<c>ListAgentKey</c>, <c>ListOfficeKey</c>): it is written only when that agent agreed to be listed, and is null otherwise.</summary>
    public Func<AgentProfile, JsonNode?>? ReadAgent { get; }
}

/// <summary>
/// The RESO Data Dictionary (2.1, as far as this module has the fields) mapped onto <see cref="Listing"/>, for the read-only Web API.
/// <c>X_</c> names are this module's own (the Data Dictionary allows local fields).
/// </summary>
public static class ResoModel
{
    public const string Namespace = "ModularBlazor.RealEstate";

    /// <summary>The RESO <c>StandardStatus</c> text of a status that can be on the market.</summary>
    public static string StatusText(ListingStatus s) => s switch
    {
        ListingStatus.ComingSoon => "Coming Soon",
        ListingStatus.ActiveUnderContract => "Active Under Contract",
        _ => s.ToString()
    };

    /// <summary>The status named by a RESO <c>StandardStatus</c> text, or null. Draft and In Review are this module's own and are not RESO values.</summary>
    public static ListingStatus? ParseStatus(string text) => Enum.GetValues<ListingStatus>().Where(s => s is not (ListingStatus.Draft or ListingStatus.InReview))
        .Cast<ListingStatus?>().FirstOrDefault(s => StatusText(s!.Value) == text);

    public static string PurposeText(ListingPurpose p) => p == ListingPurpose.ForRent ? "Rent" : "Sale";

    public static ListingPurpose? ParsePurpose(string text) => text switch { "Sale" => ListingPurpose.ForSale, "Rent" => ListingPurpose.ForRent, _ => null };

    public static string Stamp(DateTimeOffset t) => t.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'", CultureInfo.InvariantCulture);

    private static JsonNode? Of(string? v) => v is null ? null : JsonValue.Create(v);
    private static JsonNode? Of(int? v) => v is null ? null : JsonValue.Create(v.Value);
    private static JsonNode? Of(decimal? v) => v is null ? null : JsonValue.Create(v.Value);
    private static JsonNode? Of(DateTimeOffset? v) => v is null ? null : JsonValue.Create(Stamp(v.Value));

    /// <summary>The <c>Property</c> fields, in the order they are written. <c>ListingKey</c> is the key.</summary>
    public static IReadOnlyList<ResoField> Property { get; } =
    [
        new("ListingKey", EdmKind.String, nameof(Listing.ListingKey), l => Of(l.ListingKey.ToString())),
        new("StandardStatus", EdmKind.String, nameof(Listing.Status), l => Of(StatusText(l.Status))),
        new("X_Purpose", EdmKind.String, nameof(Listing.Purpose), l => Of(PurposeText(l.Purpose))),
        new("ListPrice", EdmKind.Decimal, nameof(Listing.ListPrice), l => Of(l.ListPrice)),
        new("OriginalListPrice", EdmKind.Decimal, nameof(Listing.OriginalListPrice), l => Of(l.OriginalListPrice)),
        new("X_Currency", EdmKind.String, nameof(Listing.Currency), l => Of(l.Currency)),
        new("PropertyType", EdmKind.String, nameof(Listing.PropertyType), l => Of(l.PropertyType)),
        new("PropertySubType", EdmKind.String, nameof(Listing.PropertySubType), l => Of(l.PropertySubType)),
        new("BedroomsTotal", EdmKind.Int32, nameof(Listing.BedroomsTotal), l => Of(l.BedroomsTotal)),
        new("BathroomsTotalInteger", EdmKind.Int32, nameof(Listing.BathroomsTotalInteger), l => Of(l.BathroomsTotalInteger)),
        new("LivingArea", EdmKind.Decimal, nameof(Listing.LivingArea), l => Of(l.LivingArea)),
        new("LivingAreaUnits", EdmKind.String, nameof(Listing.LivingArea), l => l.LivingArea is null ? null : Of("Square Meters"), queryable: false),
        new("YearBuilt", EdmKind.Int32, nameof(Listing.YearBuilt), l => Of(l.YearBuilt)),
        new("Furnished", EdmKind.Boolean, nameof(Listing.Furnished), l => l.Furnished is null ? null : JsonValue.Create(l.Furnished.Value)),
        new("Country", EdmKind.String, nameof(Listing.Country), l => Of(l.Country)),
        new("StateOrProvince", EdmKind.String, nameof(Listing.StateOrProvince), l => Of(l.StateOrProvince)),
        new("City", EdmKind.String, nameof(Listing.City), l => Of(l.City)),
        new("UnparsedAddress", EdmKind.String, nameof(Listing.UnparsedAddress), l => Of(l.UnparsedAddress)),
        new("Latitude", EdmKind.Double, nameof(Listing.Latitude), l => Of(l.Latitude)),
        new("Longitude", EdmKind.Double, nameof(Listing.Longitude), l => Of(l.Longitude)),
        new("PublicRemarks", EdmKind.String, nameof(Listing.PublicRemarks), l => Of(l.PublicRemarks)),
        new("OnMarketDate", EdmKind.DateTimeOffset, nameof(Listing.OnMarketDate), l => Of(l.OnMarketDate)),
        new("ModificationTimestamp", EdmKind.DateTimeOffset, nameof(Listing.ModificationTimestamp), l => Of(l.ModificationTimestamp)),
        // The agent's own user id is never published: these are the feed's keys of the agent's profile, and only while the agent is listed.
        new("ListAgentKey", EdmKind.String, nameof(Listing.ListAgentKey), _ => null, queryable: false, readAgent: p => Of(p.MemberKey.ToString())),
        new("ListOfficeKey", EdmKind.String, nameof(Listing.ListAgentKey), _ => null, queryable: false, readAgent: p => p.OfficeUnitId is { } unit ? Of(ResoMembers.OfficeKey(unit)) : null)
    ];

    public static ResoField? Find(string name) => Property.FirstOrDefault(f => f.Name == name);

    /// <summary>RESO <c>MediaCategory</c> of a media kind.</summary>
    public static string MediaCategory(MediaKind k) => k switch
    {
        MediaKind.FloorPlan => "Floor Plan",
        MediaKind.Brochure => "Brochure",
        MediaKind.Tour360 => "Virtual Tour",
        _ => "Photo"
    };

    /// <summary>The <c>Media</c> records of a listing, written as RESO's Media resource (only the public address: never a private file).</summary>
    public static JsonArray MediaOf(Listing l)
    {
        var array = new JsonArray();
        foreach (var m in l.Media.OrderBy(m => m.SortOrder))
            array.Add(new JsonObject
            {
                ["MediaKey"] = $"{l.ListingKey}-{m.SortOrder}",
                ["ResourceName"] = "Property",
                ["ResourceRecordKey"] = l.ListingKey.ToString(),
                ["MediaURL"] = m.Url,
                ["MediaCategory"] = MediaCategory(m.Kind),
                ["Order"] = m.SortOrder,
                ["ShortDescription"] = m.Caption,
                ["ModificationTimestamp"] = Stamp(l.ModificationTimestamp)
            });
        return array;
    }
}
