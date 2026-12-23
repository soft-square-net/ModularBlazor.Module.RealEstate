using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;

namespace soft.square.net.WebApi.Modules.RealEstate.Core.OpenHouseAggregate;

/// <summary>
/// A time when a listing can be visited without an appointment (RESO <c>OpenHouse</c>): when it starts and ends, and a short note for visitors.
/// It belongs to a listing and goes with it. Nothing personal is kept: it is shown publicly while the listing is on the market and the event is not over.
/// </summary>
public sealed class OpenHouse : AggregateRoot<int>, ITenantOwned
{
    public const int RemarksMaxLength = 300;
    /// <summary>The longest one event may last.</summary>
    public static readonly TimeSpan MaxDuration = TimeSpan.FromHours(12);
    /// <summary>How far ahead an event may be set.</summary>
    public static readonly TimeSpan MaxAhead = TimeSpan.FromDays(365);
    /// <summary>The most events one listing may have at a time (past ones included until they are deleted).</summary>
    public const int MaxPerListing = 30;

    private OpenHouse() { } // EF Core

    /// <summary>Set by the platform's TenantDbContext when the event is saved.</summary>
    public string TenantId { get; set; } = "";

    public int ListingId { get; private set; }
    /// <summary>The listing, for reading only (the feed names the listing by its public key).</summary>
    public Listing? Listing { get; private set; }
    /// <summary>What the feed calls the event (RESO <c>OpenHouseKey</c>).</summary>
    public Guid OpenHouseKey { get; private set; }
    public DateTimeOffset StartsAt { get; private set; }
    public DateTimeOffset EndsAt { get; private set; }
    public string? Remarks { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static OpenHouse Create(int listingId, DateTimeOffset startsAt, DateTimeOffset endsAt, string? remarks, DateTimeOffset now)
    {
        if (listingId <= 0) throw new DomainException("An open house belongs to a listing.");
        if (endsAt <= startsAt) throw new DomainException("An open house ends after it starts.");
        if (endsAt - startsAt > MaxDuration) throw new DomainException($"An open house lasts at most {MaxDuration.TotalHours:0} hours.");
        if (endsAt <= now) throw new DomainException("An open house cannot be in the past.");
        if (startsAt > now + MaxAhead) throw new DomainException("An open house is at most a year ahead.");
        var text = string.IsNullOrWhiteSpace(remarks) ? null : remarks.Trim();
        if (text is { Length: > RemarksMaxLength }) throw new DomainException($"The note is at most {RemarksMaxLength} characters.");
        return new OpenHouse { ListingId = listingId, OpenHouseKey = Guid.NewGuid(), StartsAt = startsAt.ToUniversalTime(), EndsAt = endsAt.ToUniversalTime(), Remarks = text, CreatedAt = now, UpdatedAt = now };
    }
}
