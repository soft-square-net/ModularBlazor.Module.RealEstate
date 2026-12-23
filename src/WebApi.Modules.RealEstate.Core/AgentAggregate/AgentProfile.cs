namespace soft.square.net.WebApi.Modules.RealEstate.Core.AgentAggregate;

/// <summary>
/// What an agent agreed to show in the public property feed (RESO <c>Member</c> and <c>Office</c>): their name and their agency, nothing else.
/// A row exists only while the agent agrees; withdrawing deletes it. The name and the agency's name are copied at the time the agent agrees,
/// because the feed is anonymous and cannot ask the identity service. Phone and email are never part of it.
/// </summary>
public sealed class AgentProfile : AggregateRoot<int>, ITenantOwned
{
    public const int UserIdLength = 128;
    public const int NameMaxLength = 150;
    public const int OfficeNameMaxLength = 150;
    public const int ConsentMaxLength = 400;

    private AgentProfile() { } // EF Core

    /// <summary>Set by the platform's TenantDbContext when the profile is saved.</summary>
    public string TenantId { get; set; } = "";

    /// <summary>The agent's user id (the token subject). Never published.</summary>
    public string UserId { get; private set; } = "";
    /// <summary>What the feed calls the agent (RESO <c>MemberKey</c>): not the user id.</summary>
    public Guid MemberKey { get; private set; }
    public string DisplayName { get; private set; } = "";
    /// <summary>The Organization unit shown as the agent's agency (RESO <c>OfficeKey</c>, 32 digits), when they chose one.</summary>
    public Guid? OfficeUnitId { get; private set; }
    public string? OfficeName { get; private set; }
    /// <summary>The text the agent accepted, as shown to them.</summary>
    public string ConsentText { get; private set; } = "";
    public DateTimeOffset ConsentAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public int Version { get; private set; }

    public static AgentProfile Create(string userId, string displayName, Guid? officeUnitId, string? officeName, string consentText, DateTimeOffset now)
    {
        var profile = new AgentProfile { UserId = Required(userId), MemberKey = Guid.NewGuid(), ConsentAt = now };
        profile.Set(displayName, officeUnitId, officeName, consentText, now);
        return profile;
    }

    /// <summary>Changes what is shown; the agent accepts the consent text again with it.</summary>
    public void Set(string displayName, Guid? officeUnitId, string? officeName, string consentText, DateTimeOffset now)
    {
        var name = (displayName ?? "").Trim();
        if (name.Length is 0 or > NameMaxLength) throw new DomainException($"The name shown is 1 to {NameMaxLength} characters.");
        if (string.IsNullOrWhiteSpace(consentText) || consentText.Length > ConsentMaxLength) throw new DomainException("A profile needs the consent text the agent accepted.");
        if (officeUnitId == Guid.Empty) throw new DomainException("An agency unit id cannot be empty.");
        var office = string.IsNullOrWhiteSpace(officeName) ? null : officeName.Trim();
        if (officeUnitId is not null && office is null) throw new DomainException("An agency needs a name.");
        if (officeUnitId is null && office is not null) throw new DomainException("An agency name needs its unit.");
        if (office is { Length: > OfficeNameMaxLength }) throw new DomainException($"The agency name is at most {OfficeNameMaxLength} characters.");
        if (Id != 0 && (name != DisplayName || officeUnitId != OfficeUnitId || office != OfficeName)) Version++;
        DisplayName = name;
        OfficeUnitId = officeUnitId;
        OfficeName = office;
        ConsentText = consentText;
        ConsentAt = now;
        UpdatedAt = now;
    }

    private static string Required(string userId) =>
        string.IsNullOrWhiteSpace(userId) || userId.Length > UserIdLength ? throw new DomainException("A profile belongs to a user.") : userId;
}
