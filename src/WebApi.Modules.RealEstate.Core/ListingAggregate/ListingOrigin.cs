namespace soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;

/// <summary>Where a listing's data comes from: typed in by an agent of the tenant, or kept in step with another RESO Web API by the importer.</summary>
public enum ListingOrigin
{
    Local = 0,
    Imported = 1
}
