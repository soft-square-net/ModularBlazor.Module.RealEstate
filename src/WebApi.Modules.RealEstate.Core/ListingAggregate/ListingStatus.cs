namespace soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;

/// <summary>
/// The lifecycle of a listing. <see cref="Draft"/> and <see cref="InReview"/> are this module's own (never exposed on a
/// RESO endpoint); the rest are the RESO Data Dictionary 2.1 <c>StandardStatus</c> values (Active, Active Under
/// Contract, Canceled, Closed, Coming Soon, Expired, Hold, Pending, Withdrawn). The data dictionary's Delete and
/// Incomplete have no use here: a listing is deleted while it is a draft, and a draft is the incomplete one.
/// </summary>
public enum ListingStatus
{
    Draft = 0,
    InReview = 1,
    ComingSoon = 2,
    Active = 3,
    ActiveUnderContract = 4,
    Pending = 5,
    Hold = 6,
    Closed = 7,
    Expired = 8,
    Withdrawn = 9,
    Canceled = 10
}

public static class ListingStatuses
{
    /// <summary>The statuses a listing in <paramref name="from"/> can move to. Closed and Canceled are final.</summary>
    public static IReadOnlyList<ListingStatus> Next(ListingStatus from) => from switch
    {
        ListingStatus.Draft => [ListingStatus.InReview, ListingStatus.ComingSoon, ListingStatus.Active, ListingStatus.Canceled],
        ListingStatus.InReview => [ListingStatus.Draft, ListingStatus.ComingSoon, ListingStatus.Active, ListingStatus.Canceled],
        ListingStatus.ComingSoon => [ListingStatus.Active, ListingStatus.Withdrawn, ListingStatus.Canceled],
        ListingStatus.Active => [ListingStatus.ActiveUnderContract, ListingStatus.Pending, ListingStatus.Hold, ListingStatus.Closed,
            ListingStatus.Expired, ListingStatus.Withdrawn, ListingStatus.Canceled],
        ListingStatus.ActiveUnderContract => [ListingStatus.Active, ListingStatus.Pending, ListingStatus.Closed, ListingStatus.Withdrawn, ListingStatus.Canceled],
        ListingStatus.Pending => [ListingStatus.Active, ListingStatus.Closed, ListingStatus.Withdrawn, ListingStatus.Canceled],
        ListingStatus.Hold => [ListingStatus.Active, ListingStatus.Withdrawn, ListingStatus.Canceled],
        ListingStatus.Expired => [ListingStatus.Active, ListingStatus.Withdrawn],
        ListingStatus.Withdrawn => [ListingStatus.Draft, ListingStatus.Active],
        _ => []
    };

    /// <summary>Statuses that put the listing on the public site, so they need the publish permission.</summary>
    public static bool IsPublishing(ListingStatus to) => to is ListingStatus.Active or ListingStatus.ComingSoon;

    /// <summary>
    /// The RESO <c>StandardStatus</c> text of a status, or null for the module's own (Draft, InReview), which are never
    /// served to partners.
    /// </summary>
    public static string? ToStandardStatus(ListingStatus status) => status switch
    {
        ListingStatus.Draft or ListingStatus.InReview => null,
        ListingStatus.ComingSoon => "Coming Soon",
        ListingStatus.ActiveUnderContract => "Active Under Contract",
        _ => status.ToString()
    };
}
