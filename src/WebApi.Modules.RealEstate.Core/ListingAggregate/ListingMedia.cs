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

    public const int HashLength = 64;
    public const int MaxCopyTries = 3;

    /// <summary>The same entry again after an import: keeps what was learned about the source picture (a copy, or the tries that failed).</summary>
    internal ListingMedia Carried(string? caption, int sortOrder) => new(Kind, Url, AssetId, caption, sortOrder)
    {
        SourceUrl = SourceUrl, ContentHash = ContentHash, CopyTries = CopyTries
    };

    public int Id { get; private set; }
    public int ListingId { get; private set; }
    public MediaKind Kind { get; private set; }
    public string Url { get; private set; } = "";
    public string? AssetId { get; private set; }
    /// <summary>
    /// Set when the portal keeps its own copy of the picture (phase P5): the agency's address the copy was made from. <see cref="Url"/> is then the
    /// copy's public address and <see cref="AssetId"/> the Storage file. Null for a hotlinked picture and for a file a person picked.
    /// </summary>
    public string? SourceUrl { get; private set; }
    /// <summary>SHA-256 (lowercase hex) of the copy's bytes; pictures with the same hash share one Storage file.</summary>
    public string? ContentHash { get; private set; }
    /// <summary>How many times copying this picture failed; after <see cref="MaxCopyTries"/> it stays a hotlink.</summary>
    public int CopyTries { get; private set; }

    public bool IsCopy => SourceUrl is not null;
    /// <summary>A hotlinked photo from an agency that a later run may copy.</summary>
    public bool NeedsCopy => Kind == MediaKind.Photo && SourceUrl is null && AssetId is null && CopyTries < MaxCopyTries && Url.StartsWith("https://", StringComparison.Ordinal);

    internal void BecameCopy(string publicUrl, string assetId, string hash)
    {
        SourceUrl = Url;
        Url = publicUrl;
        AssetId = assetId;
        ContentHash = hash;
        CopyTries = 0;
    }

    /// <summary>One more failed try; <paramref name="final"/> when it will never work (not a picture, too big): no more tries.</summary>
    internal void CopyFailed(bool final) => CopyTries = final ? MaxCopyTries : CopyTries + 1;

    /// <summary>Back to the agency's own address (the copy was withdrawn).</summary>
    internal void BackToHotlink()
    {
        if (SourceUrl is null) return;
        Url = SourceUrl;
        SourceUrl = null;
        AssetId = null;
        ContentHash = null;
        CopyTries = 0;
    }
    public string? Caption { get; private set; }
    /// <summary>Position in the listing (the first photo is its cover).</summary>
    public int SortOrder { get; private set; }
}
