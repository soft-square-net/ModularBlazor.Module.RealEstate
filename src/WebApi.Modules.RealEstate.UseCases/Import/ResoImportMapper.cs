using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.Measures;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Reso;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Import;

/// <summary>A source record read into this module's terms: what to write, and a fingerprint of it.</summary>
public sealed record MappedRecord(string Key, DateTimeOffset Modified, ListingDetails Details, ListingStatus Status, IReadOnlyList<MediaInput> Media, string Hash);

/// <summary>
/// The result of reading one record: the mapped record, or the reason it is left out. <see cref="Modified"/> is set whenever the record
/// had a usable <c>ModificationTimestamp</c>, so the run can move past a record that will never be importable.
/// </summary>
public sealed record MapOutcome(MappedRecord? Record, string? Skipped, DateTimeOffset? Modified = null)
{
    public static MapOutcome Skip(string reason, DateTimeOffset? modified = null) => new(null, reason, modified);
}

/// <summary>
/// The reverse of <see cref="ResoModel.Property"/>: a RESO <c>Property</c> record (JSON) becomes <see cref="ListingDetails"/>. Only the fields this
/// module has are read; the rest is ignored. Nothing a source sends is trusted: texts are cut to this module's limits, numbers must be numbers,
/// and what does not fit a rule of <see cref="Listing"/> makes the record skipped (with a reason), never the whole run fail.
/// </summary>
public static class ResoImportMapper
{
    /// <param name="sourceRoot">The source's service root: a picture address that is only a path (<c>/files/a.jpg</c>, as this module writes its own) is read against the source's host.</param>
    public static MapOutcome Map(JsonObject record, string defaultCurrency, Uri? sourceRoot = null)
    {
        var key = Text(record, "ListingKey");
        if (key is null || key.Length > Core.ImportAggregate.ImportedListing.SourceKeyLength) return MapOutcome.Skip("no usable ListingKey");
        if (!DateTimeOffset.TryParse(Text(record, "ModificationTimestamp"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var modified))
            return MapOutcome.Skip($"{Clip(key)}: no ModificationTimestamp");

        var statusText = Text(record, "StandardStatus");
        var status = statusText is null ? null : ResoModel.ParseStatus(statusText);
        if (status is null) return MapOutcome.Skip($"{Clip(key)}: status '{Clip(statusText ?? "")}' is not one this module takes", modified);

        var type = Cut(Text(record, "PropertyType"), Listing.TypeMaxLength);
        if (type is null) return MapOutcome.Skip($"{Clip(key)}: no PropertyType", modified);
        var subType = Cut(Text(record, "PropertySubType"), Listing.TypeMaxLength);

        var purpose = Text(record, "X_Purpose") is { } p ? ResoModel.ParsePurpose(p) : null;
        purpose ??= type.Contains("Lease", StringComparison.OrdinalIgnoreCase) || type.Contains("Rent", StringComparison.OrdinalIgnoreCase)
            ? ListingPurpose.ForRent : ListingPurpose.ForSale;

        var currency = Text(record, "X_Currency") is { Length: 3 } c ? c.ToUpperInvariant() : defaultCurrency.ToUpperInvariant();
        var city = Cut(Text(record, "City"), Listing.NameMaxLength);
        var country = Text(record, "Country") is { Length: 2 } cc ? cc.ToUpperInvariant() : null;

        var lat = Number(record, "Latitude");
        var lon = Number(record, "Longitude");
        if (lat is null || lon is null || lat is < -90 or > 90 || lon is < -180 or > 180) { lat = null; lon = null; }

        var details = new ListingDetails(
            Title: Title(subType ?? type, city),
            Purpose: purpose.Value,
            PropertyType: type,
            PropertySubType: subType,
            ListPrice: Number(record, "ListPrice") is { } price and >= 0 ? price : null,
            Currency: currency,
            BedroomsTotal: Whole(record, "BedroomsTotal", 0, 100),
            BathroomsTotalInteger: Whole(record, "BathroomsTotalInteger", 0, 100),
            LivingArea: Area(record),
            YearBuilt: Whole(record, "YearBuilt", 1000, 2200),
            Furnished: Flag(record, "Furnished"),
            Country: country,
            StateOrProvince: Cut(Text(record, "StateOrProvince"), Listing.NameMaxLength),
            City: city,
            UnparsedAddress: Cut(Text(record, "UnparsedAddress"), Listing.AddressMaxLength),
            Latitude: lat,
            Longitude: lon,
            PublicRemarks: Cut(Text(record, "PublicRemarks"), Listing.RemarksMaxLength));

        var media = Media(record, sourceRoot);
        return new MapOutcome(new MappedRecord(key, modified, details, status.Value, media, Hash(details, status.Value, media)), null, modified);
    }

    /// <summary>A fingerprint of what would be written: 64 hex characters, the same for the same details and status.</summary>
    public static string Hash(ListingDetails details, ListingStatus status, IReadOnlyList<MediaInput> media) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { details, status, media })))).ToLowerInvariant();

    /// <summary>
    /// The source's <c>Media</c> (when it was asked with <c>$expand=Media</c>) as picture references: the address stays the source's, nothing is
    /// downloaded or stored. Only https addresses are kept, in the source's <c>Order</c>, at most <see cref="Listing.MaxPhotos"/> photos and
    /// <see cref="Listing.MaxOtherMedia"/> of each other kind; the rest is dropped without failing the record.
    /// </summary>
    public static IReadOnlyList<MediaInput> Media(JsonObject record, Uri? sourceRoot)
    {
        if (record["Media"] is not JsonArray items) return [];
        var found = new List<(int Order, MediaInput Input)>();
        var position = 0;
        foreach (var item in items.OfType<JsonObject>())
        {
            position++;
            var url = Text(item, "MediaURL");
            if (url is null) continue;
            if (url.StartsWith('/') && !url.StartsWith("//") && sourceRoot is not null && Uri.TryCreate(new Uri(sourceRoot.GetLeftPart(UriPartial.Authority)), url, out var absolute)) url = absolute.AbsoluteUri;
            if (url.Length == 0 || url[0] == '/' || !Listing.IsPublicAddress(url)) continue;
            var kind = (Text(item, "MediaCategory") ?? "Photo").ToLowerInvariant() switch
            {
                "floor plan" => MediaKind.FloorPlan,
                "brochure" => MediaKind.Brochure,
                "virtual tour" => MediaKind.Tour360,
                "photo" => MediaKind.Photo,
                _ => (MediaKind?)null
            };
            if (kind is null) continue;
            found.Add((Whole(item, "Order", 0, 100_000) ?? position, new MediaInput(kind.Value, url, null, Cut(Text(item, "ShortDescription"), Listing.CaptionMaxLength))));
        }
        var ordered = found.OrderBy(f => f.Order).Select(f => f.Input).ToList();
        return [.. ordered.Where(m => m.Kind == MediaKind.Photo).Take(Listing.MaxPhotos)
            .Concat(ordered.Where(m => m.Kind != MediaKind.Photo).GroupBy(m => m.Kind).SelectMany(g => g.Take(Listing.MaxOtherMedia)))
            .OrderBy(m => ordered.IndexOf(m))];
    }

    private static string Title(string kind, string? city)
    {
        var text = city is null ? kind : $"{kind} - {city}";
        return text.Length > Listing.TitleMaxLength ? text[..Listing.TitleMaxLength] : text;
    }

    private static string Clip(string s) => s.Length <= 40 ? s : s[..40] + "…";

    private static string? Cut(string? text, int max)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var trimmed = text.Trim();
        return trimmed.Length > max ? trimmed[..max] : trimmed;
    }

    /// <summary>A string or a number as text; null for anything else (an object, an array, null, empty).</summary>
    private static string? Text(JsonObject record, string name)
    {
        if (!record.TryGetPropertyValue(name, out var node) || node is not JsonValue value) return null;
        var text = value.TryGetValue<string>(out var s) ? s : value.ToString();
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    private static decimal? Number(JsonObject record, string name)
    {
        if (!record.TryGetPropertyValue(name, out var node) || node is not JsonValue value) return null;
        if (value.TryGetValue<decimal>(out var d)) return d;
        return decimal.TryParse(Text(record, name), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
    }

    private static int? Whole(JsonObject record, string name, int min, int max) =>
        Number(record, name) is { } n && n == decimal.Truncate(n) && n >= min && n <= max ? (int)n : null;

    private static bool? Flag(JsonObject record, string name) =>
        record.TryGetPropertyValue(name, out var node) && node is JsonValue v && v.TryGetValue<bool>(out var b) ? b : null;

    /// <summary>The living area in square metres; ignored when the unit is not stated or not one this module knows (a number without a unit could be either).</summary>
    private static decimal? Area(JsonObject record)
    {
        if (Number(record, "LivingArea") is not { } area || area <= 0) return null;
        var unit = (Text(record, "LivingAreaUnits") ?? "").Replace(" ", "").ToLowerInvariant();
        var square = unit switch
        {
            "squaremeters" or "squaremeter" => (AreaUnit?)AreaUnit.SquareMeter,
            "squarefeet" or "squarefoot" => AreaUnit.SquareFoot,
            _ => null
        };
        return square is { } u ? Math.Round(AreaUnits.ToSquareMeters(area, u), 2) : null;
    }
}
