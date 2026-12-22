using System.Text.RegularExpressions;

namespace soft.square.net.WebApi.Modules.RealEstate.Core.LocationAggregate;

public enum LocationKind
{
    /// <summary>Egypt: a governorate (muhafazah). Other countries: the first administrative level.</summary>
    Governorate = 0,
    City = 1,
    District = 2
}

/// <summary>
/// One place of the tenant's location tree: governorate, then city, then district. Every place has an Arabic and an
/// English name; a listing points at the most specific one it knows. Rules throw <see cref="DomainException"/>.
/// </summary>
public sealed partial class Location : AggregateRoot<int>, ITenantOwned
{
    public const int NameMaxLength = 100;
    public const int CodeMaxLength = 60;

    private Location() { } // EF Core

    public string TenantId { get; set; } = "";
    public LocationKind Kind { get; private set; }
    public int? ParentId { get; private set; }
    /// <summary>A stable lower-case key (<c>cairo</c>, <c>new-cairo</c>), unique in the tenant; used in URLs and imports.</summary>
    public string Code { get; private set; } = "";
    public string NameAr { get; private set; } = "";
    public string NameEn { get; private set; } = "";
    public int Version { get; private set; }

    /// <summary>A governorate has no parent, a city has a governorate, a district has a city.</summary>
    public static Location Create(LocationKind kind, Location? parent, string code, string nameAr, string nameEn)
    {
        if (!Enum.IsDefined(kind)) throw new DomainException("Choose governorate, city or district.");
        var expected = kind == LocationKind.Governorate ? (LocationKind?)null : kind - 1;
        if (parent?.Kind != expected)
            throw new DomainException(expected is null ? "A governorate has no parent." : $"A {kind.ToString().ToLowerInvariant()} belongs to a {expected.ToString()!.ToLowerInvariant()}.");
        var location = new Location { Kind = kind, ParentId = parent?.Id };
        location.SetNames(nameAr, nameEn);
        var key = (code ?? "").Trim().ToLowerInvariant();
        if (key.Length > CodeMaxLength || !CodePattern().IsMatch(key)) throw new DomainException($"The code is lower-case letters, digits and dashes (at most {CodeMaxLength}).");
        location.Code = key;
        return location;
    }

    public void Rename(string nameAr, string nameEn)
    {
        SetNames(nameAr, nameEn);
        Version++;
    }

    private void SetNames(string nameAr, string nameEn)
    {
        NameAr = Name(nameAr, "Arabic");
        NameEn = Name(nameEn, "English");
    }

    private static string Name(string? text, string language)
    {
        var trimmed = (text ?? "").Trim();
        if (trimmed.Length is 0 or > NameMaxLength) throw new DomainException($"The {language} name is required (at most {NameMaxLength} characters).");
        return trimmed;
    }

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")] private static partial Regex CodePatternCore();
    private static Regex CodePattern() => CodePatternCore();
}
