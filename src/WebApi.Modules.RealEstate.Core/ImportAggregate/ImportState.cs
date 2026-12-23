namespace soft.square.net.WebApi.Modules.RealEstate.Core.ImportAggregate;

/// <summary>Where one import source stands in one tenant: the watermark the next run continues from, and what the last run did.</summary>
public sealed class ImportState : AggregateRoot<int>, ITenantOwned
{
    public const int ErrorLength = 500;

    private ImportState() { } // EF Core

    /// <summary>Set by the platform's TenantDbContext when the row is saved.</summary>
    public string TenantId { get; set; } = "";

    public string SourceName { get; private set; } = "";
    /// <summary>The largest source <c>ModificationTimestamp</c> written so far; the next run asks for records at or after it. Null before the first run.</summary>
    public DateTimeOffset? Watermark { get; private set; }
    public DateTimeOffset? LastRunAt { get; private set; }
    public int LastCreated { get; private set; }
    public int LastUpdated { get; private set; }
    public int LastSkipped { get; private set; }
    /// <summary>What went wrong in the last run, or null when it finished cleanly.</summary>
    public string? LastError { get; private set; }

    public static ImportState For(string sourceName) =>
        string.IsNullOrWhiteSpace(sourceName) || sourceName.Length > ImportedListing.SourceNameLength
            ? throw new DomainException("An import state needs the source's name.")
            : new() { SourceName = sourceName };

    /// <summary>Records one run. The watermark only moves forward, and only when <paramref name="watermark"/> is given.</summary>
    public void Finished(DateTimeOffset now, DateTimeOffset? watermark, int created, int updated, int skipped, string? error)
    {
        if (watermark is { } mark && (Watermark is null || mark > Watermark)) Watermark = mark;
        LastRunAt = now;
        LastCreated = created;
        LastUpdated = updated;
        LastSkipped = skipped;
        LastError = string.IsNullOrWhiteSpace(error) ? null : error.Length > ErrorLength ? error[..ErrorLength] : error;
    }
}
