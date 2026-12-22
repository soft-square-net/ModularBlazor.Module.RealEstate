namespace soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;

/// <summary>What a media file is. Photos show in the gallery, a floor plan next to them, a brochure is a download, a 360 tour a link.</summary>
public enum MediaKind
{
    Photo = 0,
    FloorPlan = 1,
    Brochure = 2,
    Tour360 = 3
}

/// <summary>One media entry as an agent sends it: the file's public address, and optionally the Storage file it came from.</summary>
public sealed record MediaInput(MediaKind Kind, string Url, string? AssetId = null, string? Caption = null);

/// <summary>
/// A photo, floor plan, brochure or 360 tour of a listing (RESO <c>Media</c> resource: <c>MediaURL</c>, <c>MediaCategory</c>, <c>Order</c>,
/// <c>ShortDescription</c>). Only the public address is kept: the file itself stays in Storage. Private files (owner documents, contracts)
/// are never media: the picker offers public files only, and the address must be an https address or one of the site's own.
/// </summary>
public sealed class ListingMedia
{
    private ListingMedia() { } // EF Core

    internal ListingMedia(MediaKind kind, string url, string? assetId, string? caption, int sortOrder)
    {
        Kind = kind;
        Url = url;
        AssetId = assetId;
        Caption = caption;
        SortOrder = sortOrder;
    }

    public int Id { get; private set; }
    public int ListingId { get; private set; }
    public MediaKind Kind { get; private set; }
    public string Url { get; private set; } = "";
    public string? AssetId { get; private set; }
    public string? Caption { get; private set; }
    /// <summary>Position in the listing (the first photo is its cover).</summary>
    public int SortOrder { get; private set; }
}
