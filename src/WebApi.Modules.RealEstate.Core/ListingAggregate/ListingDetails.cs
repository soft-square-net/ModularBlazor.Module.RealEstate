namespace soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;

public enum ListingPurpose
{
    ForSale = 0,
    ForRent = 1
}

/// <summary>
/// What an agent edits on a listing. The names follow the RESO Data Dictionary 2.1 Property resource where it has one
/// (ListPrice, BedroomsTotal, BathroomsTotalInteger, LivingArea, YearBuilt, Furnished, Country, StateOrProvince, City,
/// UnparsedAddress, Latitude, Longitude, PublicRemarks, ExpirationDate); Title, Purpose and Currency are this module's.
/// <see cref="LivingArea"/> is always square metres. <see cref="LocationId"/> is a place of the tenant's location tree.
/// </summary>
public sealed record ListingDetails(
    string Title,
    ListingPurpose Purpose,
    string PropertyType,
    string? PropertySubType = null,
    decimal? ListPrice = null,
    string Currency = "EGP",
    int? BedroomsTotal = null,
    int? BathroomsTotalInteger = null,
    decimal? LivingArea = null,
    int? YearBuilt = null,
    bool? Furnished = null,
    string? Country = null,
    string? StateOrProvince = null,
    string? City = null,
    string? UnparsedAddress = null,
    decimal? Latitude = null,
    decimal? Longitude = null,
    string? PublicRemarks = null,
    DateTimeOffset? ExpirationDate = null,
    Guid? PostPublicId = null,
    int? LocationId = null);
