using System.Text.RegularExpressions;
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

    public static Lead Create(int listingId, string agentKey, LeadInput input, DateTimeOffset now, int retentionMonths)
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

        return new Lead
        {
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
