using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Leads;

/// <summary>An enquiry as the agency's inbox shows it (personal data: only for <c>realestate.leads</c>). <see cref="Version"/> goes back with a follow-up or a delete.</summary>
public sealed record LeadDto(
    int Id, int ListingId, string AgentKey, LeadStatus Status, string Name, string? Phone, string? Email, string? Message,
    string ConsentText, string Language, DateTimeOffset ConsentAt, string? Note, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, DateTimeOffset ExpiresAt, int Version,
    string? SourceName = null, LeadForwardStatus ForwardStatus = LeadForwardStatus.None, int ForwardAttempts = 0, DateTimeOffset? ForwardedAt = null, string? ForwardError = null, DateTimeOffset? ErasedAt = null,
    string? AssignedUserId = null, string? AssignedBy = null, DateTimeOffset? AssignedAt = null)
{
    public static LeadDto From(Lead l) =>
        new(l.Id, l.ListingId, l.AgentKey, l.Status, l.Name, l.Phone, l.Email, l.Message, l.ConsentText, l.Language, l.ConsentAt, l.Note, l.CreatedAt, l.UpdatedAt, l.ExpiresAt, l.Version,
            l.SourceName, l.ForwardStatus, l.ForwardAttempts, l.ForwardedAt, l.ForwardError, l.ErasedAt, l.AssignedUserId, l.AssignedBy, l.AssignedAt);
}

/// <summary>One page of leads and the total across all pages.</summary>
public sealed record LeadPage(IReadOnlyList<LeadDto> Items, int Page, int PageSize, int Total);

/// <summary>What a visitor is told after sending an enquiry: only that it arrived (no id, so nothing can be guessed or probed).</summary>
public sealed record LeadReceipt(bool Received);

/// <summary>The consent text a visitor accepts before sending an enquiry, in their language, with the privacy page address.</summary>
public sealed record LeadConsentDto(string Language, string Text, string? PrivacyUrl);

/// <summary>How many leads a purge deleted.</summary>
public sealed record PurgeResult(int Deleted);

public static class LeadResults
{
    public static string NotFoundMessage(int id) => $"Lead {id} was not found.";

    public static string StaleMessage(int id, int current, int read) => $"Lead {id} is at version {current}, not {read}; reload it and try again.";
}
