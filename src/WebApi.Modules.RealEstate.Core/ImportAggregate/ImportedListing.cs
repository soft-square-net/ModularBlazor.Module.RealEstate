namespace soft.square.net.WebApi.Modules.RealEstate.Core.ImportAggregate;

/// <summary>
/// Which listing of the tenant mirrors which record of an import source: the source's own <c>ListingKey</c> maps to one local listing, so
/// a record that comes again updates it instead of making a second one. <see cref="ContentHash"/> is a fingerprint of what the importer
/// wrote last, so an unchanged record is not written again.
/// </summary>
public sealed class ImportedListing : AggregateRoot<int>, ITenantOwned
{
    public const int SourceNameLength = 64;
    public const int SourceKeyLength = 128;
    public const int HashLength = 64;

    private ImportedListing() { } // EF Core

    /// <summary>Set by the platform's TenantDbContext when the row is saved.</summary>
    public string TenantId { get; set; } = "";

    /// <summary>The configured name of the source (the key under <c>RealEstate:Import:Sources</c>).</summary>
    public string SourceName { get; private set; } = "";
    /// <summary>The source's <c>ListingKey</c>, as text: another system may not use GUIDs.</summary>
    public string SourceKey { get; private set; } = "";
    public int ListingId { get; private set; }
    /// <summary>The source's <c>ModificationTimestamp</c> of the version last written.</summary>
    public DateTimeOffset SourceModifiedAt { get; private set; }
    public string ContentHash { get; private set; } = "";
    public DateTimeOffset LastSeenAt { get; private set; }
    /// <summary>When a full pass found the record gone from the source and the listing was taken down; null while the source serves it.</summary>
    public DateTimeOffset? TakenDownAt { get; private set; }

    public void TakenDown(DateTimeOffset now) => TakenDownAt = now;

    public static ImportedListing Create(string sourceName, string sourceKey, int listingId, DateTimeOffset sourceModifiedAt, string hash, DateTimeOffset now) =>
        new()
        {
            SourceName = Bounded(sourceName, SourceNameLength, "source name"),
            SourceKey = Bounded(sourceKey, SourceKeyLength, "source key"),
            ListingId = listingId,
            SourceModifiedAt = sourceModifiedAt,
            ContentHash = Bounded(hash, HashLength, "hash"),
            LastSeenAt = now
        };

    /// <summary>The source served this record again: remember when, and what was written if it changed.</summary>
    public void Seen(DateTimeOffset sourceModifiedAt, string hash, DateTimeOffset now)
    {
        SourceModifiedAt = sourceModifiedAt;
        ContentHash = Bounded(hash, HashLength, "hash");
        LastSeenAt = now;
        TakenDownAt = null;
    }

    private static string Bounded(string text, int max, string what) =>
        string.IsNullOrWhiteSpace(text) || text.Length > max ? throw new DomainException($"An imported listing needs its {what} (at most {max} characters).") : text;
}
