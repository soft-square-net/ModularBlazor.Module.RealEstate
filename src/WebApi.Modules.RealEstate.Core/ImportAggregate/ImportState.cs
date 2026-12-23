namespace soft.square.net.WebApi.Modules.RealEstate.Core.ImportAggregate;

/// <summary>Where one import source stands in one tenant: the watermark the next run continues from, and what the last run did.</summary>
public sealed class ImportState : AggregateRoot<int>, ITenantOwned
{
    public const int ErrorLength = 500;
    public const int ReasonsLength = 2000;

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
    public int LastExpired { get; private set; }
    /// <summary>Why records were skipped in the last run, one per line (at most 20 lines, <see cref="ReasonsLength"/> characters): for the report.</summary>
    public string? LastSkipReasons { get; private set; }
    /// <summary>When the last full pass (which takes down what the source no longer serves) finished; null before the first.</summary>
    public DateTimeOffset? LastFullPassAt { get; private set; }
    /// <summary>How many runs in a row failed; 0 after a clean run.</summary>
    public int Failures { get; private set; }
    /// <summary>No run before this time (after failures: 1 h, 2 h, 4 h, up to 24 h).</summary>
    public DateTimeOffset? BackoffUntil { get; private set; }
    /// <summary>One run per source at a time: set while a run works, so another instance of the host leaves the source alone. It is a concurrency token, and a lock a crashed run left runs out by itself.</summary>
    public DateTimeOffset? LockedUntil { get; private set; }

    /// <summary>What the last picture-copy pass did (phase P5): copied, failed, skipped (not a picture, too big, over the budget), and when. Null before the first.</summary>
    public DateTimeOffset? PicturesAt { get; private set; }
    public int PicturesCopied { get; private set; }
    public int PicturesFailed { get; private set; }
    public int PicturesSkipped { get; private set; }

    public void PicturesDone(DateTimeOffset at, int copied, int failed, int skipped)
    {
        PicturesAt = at;
        PicturesCopied = copied;
        PicturesFailed = failed;
        PicturesSkipped = skipped;
    }

    public static readonly TimeSpan FullPassEvery = TimeSpan.FromDays(7);
    public static readonly TimeSpan LockFor = TimeSpan.FromMinutes(30);

    public bool IsBackingOff(DateTimeOffset now) => BackoffUntil is { } until && until > now;
    public bool IsLocked(DateTimeOffset now) => LockedUntil is { } until && until > now;
    public bool FullPassDue(DateTimeOffset now) => LastFullPassAt is not { } last || now - last >= FullPassEvery;

    /// <summary>Takes the run lock; false when another run holds it.</summary>
    public bool TryLock(DateTimeOffset now)
    {
        if (IsLocked(now)) return false;
        LockedUntil = now + LockFor;
        return true;
    }

    /// <summary>The source was switched off and on again: read everything once more (the watermark and the weekly pass start over), and forget old failures.</summary>
    public void Reset()
    {
        Watermark = null;
        LastRunAt = null; // due at once
        LastFullPassAt = null;
        Failures = 0;
        BackoffUntil = null;
        LastError = null;
    }

    public static TimeSpan BackoffAfter(int failures) => TimeSpan.FromHours(Math.Min(Math.Pow(2, Math.Max(failures - 1, 0)), 24));

    public static ImportState For(string sourceName) =>
        string.IsNullOrWhiteSpace(sourceName) || sourceName.Length > ImportedListing.SourceNameLength
            ? throw new DomainException("An import state needs the source's name.")
            : new() { SourceName = sourceName };

    /// <summary>Records one run. The watermark only moves forward, and only when <paramref name="watermark"/> is given.</summary>
    public void Finished(DateTimeOffset now, DateTimeOffset? watermark, int created, int updated, int skipped, string? error, int expired = 0, bool fullPass = false, IReadOnlyList<string>? skipReasons = null)
    {
        var reasons = skipReasons is { Count: > 0 } ? string.Join('\n', skipReasons) : null;
        LastSkipReasons = reasons is { Length: > ReasonsLength } ? reasons[..ReasonsLength] : reasons;
        if (watermark is { } mark && (Watermark is null || mark > Watermark)) Watermark = mark;
        LastRunAt = now;
        LastCreated = created;
        LastUpdated = updated;
        LastSkipped = skipped;
        LastExpired = expired;
        if (fullPass) LastFullPassAt = now;
        LockedUntil = null;
        LastError = string.IsNullOrWhiteSpace(error) ? null : error.Length > ErrorLength ? error[..ErrorLength] : error;
        Failures = LastError is null ? 0 : Failures + 1;
        BackoffUntil = LastError is null ? null : now + BackoffAfter(Failures);
    }
}
