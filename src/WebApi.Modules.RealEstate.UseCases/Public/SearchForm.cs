using System.Globalization;
using System.Text;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.Measures;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Public;

/// <summary>
/// What a reader typed into the public search. Digits may be Arabic-Indic (<c>٣٠٠٠٠٠٠</c>); anything unreadable is left out, never an
/// error (a search page always answers). Text is at most 100 characters and at least two.
/// </summary>
public sealed record SearchForm(ListingPurpose? Purpose, string? City, string? PropertyType, decimal? MinPrice, decimal? MaxPrice, int? MinBedrooms, string? Text, string? Agency = null)
{
    public const int MaxText = 100;

    public static SearchForm Parse(string? query)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in (query ?? "").Split('&', StringSplitOptions.RemoveEmptyEntries).Take(20))
        {
            var pair = part.Split('=', 2);
            var key = Decode(pair[0]);
            if (key.Length > 0 && pair.Length == 2 && !values.ContainsKey(key)) values[key] = Decode(pair[1]).Trim();
        }
        string? Text(string key, int max = MaxText) =>
            values.TryGetValue(key, out var v) && v.Length >= 2 ? (v.Length > max ? v[..max] : v) : null;
        decimal? Money(string key) => values.TryGetValue(key, out var v) && ArabicDigits.ParseDecimal(v) is { } d and >= 0 and <= 1_000_000_000_000m ? d : null;
        int? Count(string key) => values.TryGetValue(key, out var v) && ArabicDigits.ParseDecimal(v) is { } d and >= 0 and <= 50 ? (int)d : null;
        var min = Money("min");
        var max = Money("max");
        if (min > max) (min, max) = (max, min);
        return new SearchForm(
            values.TryGetValue("purpose", out var p) ? p.ToLowerInvariant() switch { "sale" => ListingPurpose.ForSale, "rent" => ListingPurpose.ForRent, _ => null } : null,
            Text("city"), Text("type"), min, max, Count("beds"), Text("q"),
            values.TryGetValue("agency", out var ag) ? PublicAgencies.ValidSlug(ag.ToLowerInvariant()) : null);
    }

    /// <summary>The query string (encoded, no leading <c>?</c>) of what is set, in a fixed order: the page's canonical address.</summary>
    public string ToQuery()
    {
        var sb = new StringBuilder();
        void Add(string key, string? value)
        {
            if (value is null) return;
            if (sb.Length > 0) sb.Append('&');
            sb.Append(key).Append('=').Append(Uri.EscapeDataString(value));
        }
        Add("purpose", Purpose switch { ListingPurpose.ForSale => "sale", ListingPurpose.ForRent => "rent", _ => null });
        Add("city", City);
        Add("type", PropertyType);
        Add("min", MinPrice?.ToString(CultureInfo.InvariantCulture));
        Add("max", MaxPrice?.ToString(CultureInfo.InvariantCulture));
        Add("beds", MinBedrooms?.ToString(CultureInfo.InvariantCulture));
        Add("q", Text);
        Add("agency", Agency);
        return sb.ToString();
    }

    private static string Decode(string s)
    {
        try { return Uri.UnescapeDataString(s.Replace('+', ' ')); }
        catch (UriFormatException) { return ""; }
    }
}
