namespace soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;

/// <summary>
/// One happening this module told the workflows of the domain <c>realestate</c> about (<c>submitted</c>, <c>resubmitted</c>,
/// <c>withdrawn</c>). The notice carries only its id; when the engine asks, the module confirms from this row, so a forged
/// or repeated notice starts nothing. For a start, <see cref="RunId"/> is the run the module confirmed (set once).
/// </summary>
public sealed class ReviewOccurrence : ITenantOwned
{
    public const int EventMaxLength = 24;

    public string Id { get; set; } = "";
    public int ListingId { get; set; }
    public string Event { get; set; } = "";
    public string? RunId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string TenantId { get; set; } = "";
}

/// <summary>
/// A workflow command this module carried out: its id, a hash of the request and the answer given, so the same command sent
/// again gets the same answer and a different command with that id is refused.
/// </summary>
public sealed class AppliedReviewCommand : ITenantOwned
{
    public const int ResponseMaxLength = 1000;

    public string CommandId { get; set; } = "";
    public string RequestHash { get; set; } = "";
    public string Response { get; set; } = "";
    public DateTimeOffset AppliedAt { get; set; }
    public string TenantId { get; set; } = "";
}
