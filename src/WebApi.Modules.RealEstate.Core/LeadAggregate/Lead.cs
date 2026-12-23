using System.Text.RegularExpressions;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.Measures;

namespace soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate;

/// <summary>Where a lead is in the agent's follow-up.</summary>
public enum LeadStatus
{
    New = 0,
    Contacted = 1,
    Qualified = 2,
    Closed = 3,
    Spam = 4
}

/// <summary>Where a portal's lead is on its way to the agency that owns the listing. <see cref="None"/>: not a forwarded lead (the portal's own listing).</summary>
public enum LeadForwardStatus
{
    None = 0,
    Pending = 1,
    Delivered = 2,
    Failed = 3
}

/// <summary>What a visitor sends to ask about a listing: personal data, so it is minimal and always carries the consent text the visitor saw.</summary>
public sealed record LeadInput(string Name, string? Phone, string? Email, string? Message, string ConsentText, string Language);

/// <summary>
/// A visitor's enquiry about a listing (a buyer or tenant lead). It belongs to the agency (tenant) that owns the listing; nothing here is ever
/// published, indexed or put in an event. Collected only with consent: the exact text the visitor accepted, its time and a version are stored
/// with the lead. It expires (<see cref="ExpiresAt"/>, set from the tenant's retention setting) and can be deleted on request.
/// </summary>
public sealed partial class Lead : AggregateRoot<int>, ITenantOwned
{
    public const int NameMaxLength = 100;
    public const int PhoneMaxLength = 32;
    public const int EmailMaxLength = 200;
    public const int MessageMaxLength = 1000;
    public const int NoteMaxLength = 1000;
    public const int ConsentMaxLength = 600;
    public const int UserIdLength = 128;
    public const int LanguageMaxLength = 8;
    public const int SourceNameMaxLength = 64;
    public const int ForwardErrorMaxLength = 200;
    /// <summary>A forward that failed this many times in a row is given up: staff see "not delivered" and may try again.</summary>
    public const int MaxForwardAttempts = 8;

    private Lead() { } // EF Core

    /// <summary>Set by the platform's TenantDbContext when the lead is saved.</summary>
    public string TenantId { get; set; } = "";

    public int ListingId { get; private set; }
    /// <summary>The agent who owned the listing when the lead came in: who the lead is for.</summary>
    public string AgentKey { get; private set; } = "";
    public LeadStatus Status { get; private set; }
    public string Name { get; private set; } = "";
    public string? Phone { get; private set; }
    public string? Email { get; private set; }
    public string? Message { get; private set; }
    /// <summary>The text the visitor accepted, as shown to them.</summary>
    public string ConsentText { get; private set; } = "";
    public string Language { get; private set; } = "ar";
    public DateTimeOffset ConsentAt { get; private set; }
    /// <summary>The agent's private note (never shown to the visitor).</summary>
    public string? Note { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    /// <summary>After this time the lead is due for deletion (the retention job).</summary>
    public DateTimeOffset ExpiresAt { get; private set; }
    public int Version { get; private set; }

    /// <summary>
    /// The user (a user id, never a name) this lead was handed to for follow-up. Null: nobody yet, the listing's agent (<see cref="AgentKey"/>) is the contact.
    /// A person's id only; their name is looked up when shown.
    /// </summary>
    public string? AssignedUserId { get; private set; }
    /// <summary>Who made the last assignment (a user id), and when.</summary>
    public string? AssignedBy { get; private set; }
    public DateTimeOffset? AssignedAt { get; private set; }

    /// <summary>
    /// The Organization unit path of the listing the lead is about (<c>/{root}/.../{unit}</c>, 32-digit ids), copied when the lead came in and kept in step when the
    /// listing's unit changes or the unit moves, so rights granted on a unit cover its leads. Null: the listing has no unit.
    /// </summary>
    public string? UnitPath { get; private set; }

    /// <summary>The grant scopes of the unit and every ancestor (<c>unit:{id}</c>); none without a unit.</summary>
    public IReadOnlyList<string> Scopes => UnitPathRules.Scopes(UnitPath);

    /// <summary>
    /// Whether the lead is <paramref name="userId"/>'s own: assigned to them, or assigned to nobody and about their own listing. Owners read and follow up their leads
    /// without any grant.
    /// </summary>
    public bool IsOwnedBy(string userId) =>
        !string.IsNullOrEmpty(userId) && (string.Equals(AssignedUserId, userId, StringComparison.Ordinal) || (AssignedUserId is null && string.Equals(AgentKey, userId, StringComparison.Ordinal)));

    /// <summary>Follows the listing's unit (null: it has none). Not a change of the lead's content: the version stays. True when it changed.</summary>
    public bool SetUnitPath(string? path)
    {
        var text = string.IsNullOrWhiteSpace(path) ? null : path.Trim();
        if (text is { Length: > UnitPathRules.MaxLength }) throw new DomainException("The unit path is too long.");
        if (string.Equals(text, UnitPath, StringComparison.Ordinal)) return false;
        UnitPath = text;
        return true;
    }

    /// <summary>A moved unit: the stored path moves with it. True when it changed.</summary>
    public bool RebaseUnit(string oldPath, string newPath)
    {
        if (UnitPathRules.Rebase(UnitPath, oldPath, newPath) is not { } rebased) return false;
        UnitPath = rebased;
        return true;
    }

    /// <summary>For a lead about an agency's listing on a portal: the agency's source name (<c>agency:slug</c>). Null for the portal's own listings.</summary>
    public string? SourceName { get; private set; }
    public LeadForwardStatus ForwardStatus { get; private set; }
    public int ForwardAttempts { get; private set; }
    /// <summary>When the forwarder tries next (while <see cref="ForwardStatus"/> is Pending).</summary>
    public DateTimeOffset? NextForwardAt { get; private set; }
    public DateTimeOffset? ForwardedAt { get; private set; }
    /// <summary>Why the last attempt failed (a safe sentence: no body, no secret).</summary>
    public string? ForwardError { get; private set; }
    /// <summary>When the contact details were erased (after the agency accepted the lead); the consent record stays.</summary>
    public DateTimeOffset? ErasedAt { get; private set; }

    /// <summary>
    /// The wait before attempt number <paramref name="attempt"/> (1 is the first retry): 1 minute, then 5, 30, 2 hours, 6, 12, 24 hours.
    /// </summary>
    public static TimeSpan Backoff(int attempt) => attempt switch
    {
        <= 1 => TimeSpan.FromMinutes(1),
        2 => TimeSpan.FromMinutes(5),
        3 => TimeSpan.FromMinutes(30),
        4 => TimeSpan.FromHours(2),
        5 => TimeSpan.FromHours(6),
        6 => TimeSpan.FromHours(12),
        _ => TimeSpan.FromHours(24)
    };

    public static Lead Create(int listingId, string agentKey, LeadInput input, DateTimeOffset now, int retentionMonths, string? sourceName = null, string? note = null, string? unitPath = null)
    {
        var name = (input.Name ?? "").Trim();
        if (name.Length is 0 or > NameMaxLength) throw new DomainException($"Give a name of 1 to {NameMaxLength} characters.");
        var phone = NormalizePhone(input.Phone);
        var email = string.IsNullOrWhiteSpace(input.Email) ? null : input.Email.Trim();
        if (phone is null && email is null) throw new DomainException("Give a phone number or an email address so the agent can answer.");
        if (email is not null && (email.Length > EmailMaxLength || !EmailPattern().IsMatch(email))) throw new DomainException("The email address is not valid.");
        var message = string.IsNullOrWhiteSpace(input.Message) ? null : input.Message.Trim();
        if (message is { Length: > MessageMaxLength }) throw new DomainException($"The message is at most {MessageMaxLength} characters.");
        if (string.IsNullOrWhiteSpace(input.ConsentText) || input.ConsentText.Length > ConsentMaxLength) throw new DomainException("A lead needs the consent text the visitor accepted.");
        if (string.IsNullOrWhiteSpace(agentKey) || agentKey.Length > UserIdLength) throw new DomainException("A lead needs the listing's agent.");
        if (retentionMonths is < 1 or > 120) throw new DomainException("Retention is 1 to 120 months.");
        var language = string.IsNullOrWhiteSpace(input.Language) ? "ar" : input.Language.Trim().ToLowerInvariant();
        if (language.Length > LanguageMaxLength) throw new DomainException("The language code is too long.");

        if (sourceName is { Length: > SourceNameMaxLength }) throw new DomainException("The source name is too long.");
        var text = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (text is { Length: > NoteMaxLength }) throw new DomainException($"The note is at most {NoteMaxLength} characters.");

        return new Lead
        {
            SourceName = string.IsNullOrWhiteSpace(sourceName) ? null : sourceName,
            UnitPath = string.IsNullOrWhiteSpace(unitPath) ? null : unitPath.Trim(),
            ForwardStatus = string.IsNullOrWhiteSpace(sourceName) ? LeadForwardStatus.None : LeadForwardStatus.Pending,
            NextForwardAt = string.IsNullOrWhiteSpace(sourceName) ? null : now,
            Note = text,
            ListingId = listingId,
            AgentKey = agentKey,
            Status = LeadStatus.New,
            Name = name,
            Phone = phone,
            Email = email,
            Message = message,
            ConsentText = input.ConsentText,
            Language = language,
            ConsentAt = now,
            CreatedAt = now,
            UpdatedAt = now,
            ExpiresAt = now.AddMonths(retentionMonths)
        };
    }

    /// <summary>The agency accepted the lead: it is delivered, and the portal erases the contact details it has no use for any more.</summary>
    public void ForwardSucceeded(DateTimeOffset now)
    {
        if (ForwardStatus != LeadForwardStatus.Pending) throw new DomainException("Only a lead that waits to be forwarded can be delivered.");
        ForwardStatus = LeadForwardStatus.Delivered;
        ForwardedAt = now;
        NextForwardAt = null;
        ForwardError = null;
        ForwardAttempts++;
        Name = "";
        Phone = null;
        Email = null;
        Message = null;
        Note = null;
        ErasedAt = now;
        UpdatedAt = now;
        Version++;
    }

    /// <summary>
    /// An attempt failed. A permanent failure (the agency refused the lead for good) or the last allowed attempt ends the forwarding (Failed: the contact
    /// details stay, so staff can answer the visitor or try again); any other failure schedules the next attempt with a back-off.
    /// </summary>
    public void ForwardFailed(string error, bool permanent, DateTimeOffset now)
    {
        if (ForwardStatus != LeadForwardStatus.Pending) throw new DomainException("Only a lead that waits to be forwarded can fail.");
        ForwardAttempts++;
        ForwardError = Shorten(error);
        UpdatedAt = now;
        Version++;
        if (permanent || ForwardAttempts >= MaxForwardAttempts)
        {
            ForwardStatus = LeadForwardStatus.Failed;
            NextForwardAt = null;
        }
        else NextForwardAt = now + Backoff(ForwardAttempts);
    }

    /// <summary>Staff try a lead that was given up on again (it still has its contact details).</summary>
    public void RetryForward(DateTimeOffset now)
    {
        if (ForwardStatus != LeadForwardStatus.Failed) throw new DomainException("Only a lead that was not delivered can be forwarded again.");
        ForwardStatus = LeadForwardStatus.Pending;
        ForwardAttempts = 0;
        ForwardError = null;
        NextForwardAt = now;
        UpdatedAt = now;
        Version++;
    }

    private static string Shorten(string text) => string.IsNullOrWhiteSpace(text) ? "unknown error" : text.Length > ForwardErrorMaxLength ? text[..ForwardErrorMaxLength] : text;

    /// <summary>
    /// Hands the lead to <paramref name="userId"/> (null: takes it back, nobody is responsible). True when something changed; handing it to whoever has it
    /// already changes nothing and does not bump the version. A lead that was passed on to a portal agency belongs to that agency and cannot be assigned.
    /// </summary>
    public bool Assign(string? userId, string by, DateTimeOffset now)
    {
        if (SourceName is not null) throw new DomainException("This lead was passed on to the agency; it cannot be assigned here.");
        var user = string.IsNullOrWhiteSpace(userId) ? null : userId.Trim();
        if (user is { Length: > UserIdLength }) throw new DomainException("The user id is too long.");
        if (string.IsNullOrWhiteSpace(by) || by.Length > UserIdLength) throw new DomainException("An assignment is made by a user.");
        if (string.Equals(user, AssignedUserId, StringComparison.Ordinal)) return false;
        AssignedUserId = user;
        AssignedBy = by;
        AssignedAt = now;
        UpdatedAt = now;
        Version++;
        return true;
    }

    /// <summary>Follow-up: the status and the agent's private note.</summary>
    public void Follow(LeadStatus status, string? note, DateTimeOffset now)
    {
        var text = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (text is { Length: > NoteMaxLength }) throw new DomainException($"The note is at most {NoteMaxLength} characters.");
        Status = status;
        Note = text;
        UpdatedAt = now;
        Version++;
    }

    /// <summary>Digits (Arabic digits allowed), an optional leading +, 7 to 15 digits; spaces, dashes and brackets are dropped. Null when empty.</summary>
    public static string? NormalizePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return null;
        var plus = phone.TrimStart().StartsWith('+');
        var text = ArabicDigits.Normalize(phone);
        var digits = new string([.. text.Where(char.IsAsciiDigit)]);
        if (digits.Length is < 7 or > 15 || text.Any(c => !char.IsAsciiDigit(c) && !" +-()./".Contains(c)))
            throw new DomainException("The phone number is not valid (7 to 15 digits).");
        return plus ? "+" + digits : digits;
    }

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex EmailPattern();
}
