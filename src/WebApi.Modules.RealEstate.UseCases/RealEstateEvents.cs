using System.Globalization;
using soft.square.net.WebApi.Contracts.Live;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases;

/// <summary>
/// The module's integration events and live topics, in one place.
/// <list type="bullet">
/// <item>Event types are <c>&lt;module&gt;.&lt;event&gt;.v&lt;n&gt;</c>. Never change a published version's data: add a
/// <c>v2</c> next to it.</item>
/// <item>Other modules subscribe with their own copy of the data record; nothing here is shared with them.</item>
/// <item>The patterns this module subscribes to are listed twice: in the manifest (<see cref="Subscriptions"/>, read by
/// the host at install to bind the module's queue) and in <c>ServiceConfigs</c> (the handlers).</item>
/// <item>Live topics are <c>realestate:&lt;kind&gt;:&lt;key&gt;</c>; the manifest declares each kind with the
/// permission a subscriber needs (<see cref="LiveTopicKinds"/>).</item>
/// </list>
/// </summary>
public static class RealEstateEvents
{
    /// <summary>Published when a listing's details are edited, in the same save as the change.</summary>
    public const string ListingChanged = "realestate.listing-changed.v1";

    /// <summary>Published when a listing moves along its lifecycle (Draft to Active, Active to Closed, ...).</summary>
    public const string ListingStatusChanged = "realestate.listing-status-changed.v1";

    /// <summary>Published when a visitor's enquiry is stored. The data holds ids only: never the visitor's name, phone, email or message.</summary>
    public const string LeadReceived = "realestate.lead-received.v1";

    /// <summary>Published when a lead is handed to a user or taken back. Ids only: no name, no contact detail.</summary>
    public const string LeadAssigned = "realestate.lead-assigned.v1";

    /// <summary>What a lead event is about: <c>lead:{id}</c>.</summary>
    public static string LeadSubject(int id) => $"lead:{id.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>Every listing event of this module ('*' matches inside one word).</summary>
    public const string AnyListingEvent = "realestate.listing-*.v1";

    /// <summary>The patterns of the events this module handles (the manifest's <c>Subscriptions</c>).</summary>
    public static IReadOnlyList<string> Subscriptions { get; } = [AnyListingEvent, Units.OrgUnitMovedHandler.Type];

    /// <summary>What an event is about: <c>listing:{id}</c>.</summary>
    public static string ListingSubject(int id) => $"listing:{id.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>The live topic kind of one listing: <c>realestate:listing:{id}</c>.</summary>
    public const string ListingTopicKind = "listing";

    /// <summary>The live topic kinds this module offers, with the permission a subscriber needs (the manifest's <c>LiveTopics</c>).</summary>
    public static IReadOnlyList<LiveTopic> LiveTopicKinds { get; } = [new(ListingTopicKind, RealEstatePermissions.Read)];

    /// <summary>The live topic of one listing; a browser subscribes to the same text through <c>ILiveChannel</c>.</summary>
    public static string ListingTopic(int id) => LiveTopics.Of("realestate", ListingTopicKind, id.ToString(CultureInfo.InvariantCulture));
}

/// <summary>The data of <see cref="RealEstateEvents.ListingChanged"/>.</summary>
/// <summary>The data of <see cref="RealEstateEvents.LeadReceived"/>: ids only, so a subscriber (a notification, an email) reads the lead through the API if it may.</summary>
public sealed record LeadReceived(int LeadId, int ListingId, string AgentKey);

/// <summary>The data of <see cref="RealEstateEvents.LeadAssigned"/>: <see cref="AssignedUserId"/> is null when the lead was taken back.</summary>
public sealed record LeadAssigned(int LeadId, int ListingId, string? AssignedUserId, string? PreviousUserId);

public sealed record ListingChanged(int Id, int Version, string Title);

/// <summary>The data of <see cref="RealEstateEvents.ListingStatusChanged"/>: the statuses are the enum names.</summary>
public sealed record ListingStatusChanged(int Id, int Version, string From, string To);
