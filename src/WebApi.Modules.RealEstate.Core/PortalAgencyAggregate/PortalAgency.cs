using System.Text.RegularExpressions;

namespace soft.square.net.WebApi.Modules.RealEstate.Core.PortalAgencyAggregate;

/// <summary>
/// An agency the portal reads listings from (phase T8): its business data and how to reach its RESO Web API. The portal's staff manage these
/// on a page instead of editing the host's configuration. Only <em>business</em> data lives here (names, a public phone, a public website),
/// never a person's data. The client secret is kept only in protected form (<see cref="ProtectedSecret"/>), write-only: no endpoint returns it.
/// An agency is read only while <see cref="Enabled"/>, and it cannot be enabled before someone accepted the republishing agreement.
/// </summary>
public sealed partial class PortalAgency : AggregateRoot<int>, ITenantOwned
{
    public const int SlugMaxLength = 40;
    public const int NameMaxLength = 120;
    public const int PhoneMaxLength = 32;
    public const int UrlMaxLength = 300;
    public const int RemoteTenantMaxLength = 64;
    public const int ClientIdMaxLength = 128;
    public const int SecretMaxLength = 1000;
    public const int ScopeMaxLength = 200;
    public const int UserIdLength = 128;
    public const int AgreementVersionMaxLength = 40;
    public const int MinIntervalMinutes = 15;
    public const int MaxIntervalMinutes = 7 * 24 * 60;
    public const int DefaultIntervalMinutes = 60;

    /// <summary>The prefix of the name an agency's listings carry as their import source, so it cannot clash with a configured source.</summary>
    public const string SourcePrefix = "agency:";

    private PortalAgency() { } // EF Core

    /// <summary>Set by the platform's TenantDbContext when the agency is saved.</summary>
    public string TenantId { get; set; } = "";

    /// <summary>Short, lowercase, stable: part of the agency's page address and of its import source name.</summary>
    public string Slug { get; private set; } = "";
    public string NameAr { get; private set; } = "";
    public string NameEn { get; private set; } = "";
    /// <summary>The agency's public business phone (not a person's).</summary>
    public string? Phone { get; private set; }
    public string? Website { get; private set; }

    public string BaseUrl { get; private set; } = "";
    public string? RemoteTenant { get; private set; }
    public string? TokenUrl { get; private set; }
    public string? ClientId { get; private set; }
    /// <summary>The client secret, protected for this tenant and agency. Never returned, never logged.</summary>
    public string? ProtectedSecret { get; private set; }
    public string? Scope { get; private set; }
    /// <summary>The user of the portal every imported listing of this agency belongs to.</summary>
    public string ListAgentUserId { get; private set; } = "";
    public string DefaultCurrency { get; private set; } = "EGP";
    public int IntervalMinutes { get; private set; } = DefaultIntervalMinutes;

    public bool Enabled { get; private set; }
    /// <summary>Set when the agency is switched off: its listings are still being taken down (a job finishes what a request began).</summary>
    public bool TakeDownPending { get; private set; }

    /// <summary>
    /// Whether the portal keeps its own copies of this agency's photos (phase P5). Off by default; it changes only while the agency is switched off, and turning
    /// it on needs the copy agreement (<see cref="CopyAgreementVersion"/>), which is stronger than showing the listings.
    /// </summary>
    public bool CopyPictures { get; private set; }
    public string? CopyAgreementVersion { get; private set; }
    public string? CopyAgreementBy { get; private set; }
    public DateTimeOffset? CopyAgreementAt { get; private set; }
    /// <summary>Set when copies must be deleted (copying was turned off, the agency was switched off or deleted): a job finishes it.</summary>
    public bool CopyCleanupPending { get; private set; }

    public string? AgreementVersion { get; private set; }
    public string? AgreementBy { get; private set; }
    public DateTimeOffset? AgreementAt { get; private set; }

    /// <summary>Set when the agency was deleted: it is hidden and never read, and can be restored.</summary>
    public DateTimeOffset? DeletedAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public int Version { get; private set; }

    /// <summary>The name this agency's imported listings carry as their import source.</summary>
    public string SourceName => SourcePrefix + Slug;

    public bool HasSecret => !string.IsNullOrEmpty(ProtectedSecret);
    public bool IsDeleted => DeletedAt is not null;

    public static PortalAgency Create(PortalAgencyDetails details, DateTimeOffset now)
    {
        var agency = new PortalAgency { Slug = CheckSlug(details.Slug), CreatedAt = now };
        agency.SetConnection(details);
        agency.SetPublicData(details);
        agency.SetInterval(details.IntervalMinutes);
        agency.UpdatedAt = now;
        return agency;
    }

    /// <summary>Changes the names, contact data and interval (any time). The connection (address, tenant, client, agent user, currency) changes only while the agency is switched off.</summary>
    public void Update(PortalAgencyDetails details, DateTimeOffset now)
    {
        EnsureNotDeleted();
        if (!string.Equals(details.Slug, Slug, StringComparison.Ordinal)) throw new DomainException("An agency's short name cannot be changed.");
        var connectionChanges = !string.Equals(details.BaseUrl?.Trim(), BaseUrl, StringComparison.Ordinal)
            || !string.Equals(Blank(details.RemoteTenant), RemoteTenant, StringComparison.Ordinal)
            || !string.Equals(Blank(details.TokenUrl), TokenUrl, StringComparison.Ordinal)
            || !string.Equals(Blank(details.ClientId), ClientId, StringComparison.Ordinal)
            || !string.Equals(Blank(details.Scope), Scope, StringComparison.Ordinal)
            || !string.Equals(details.ListAgentUserId?.Trim(), ListAgentUserId, StringComparison.Ordinal)
            || !string.Equals(details.DefaultCurrency?.Trim().ToUpperInvariant(), DefaultCurrency, StringComparison.Ordinal);
        if (connectionChanges)
        {
            if (Enabled) throw new DomainException("Switch the agency off before changing how it is reached.");
            SetConnection(details);
        }
        SetPublicData(details);
        SetInterval(details.IntervalMinutes);
        Touch(now);
    }

    /// <summary>Replaces the protected secret (pass the already protected text), or removes it when null.</summary>
    public void SetProtectedSecret(string? protectedValue, DateTimeOffset now)
    {
        EnsureNotDeleted();
        if (protectedValue is { Length: > SecretMaxLength }) throw new DomainException("The protected secret is too long.");
        ProtectedSecret = string.IsNullOrEmpty(protectedValue) ? null : protectedValue;
        Touch(now);
    }

    /// <summary>The portal's staff accepted the republishing agreement of this version for this agency.</summary>
    public void AcceptAgreement(string version, string userId, DateTimeOffset now)
    {
        EnsureNotDeleted();
        if (string.IsNullOrWhiteSpace(version) || version.Length > AgreementVersionMaxLength) throw new DomainException("The agreement has no version.");
        if (string.IsNullOrWhiteSpace(userId) || userId.Length > UserIdLength) throw new DomainException("An agreement is accepted by a user.");
        AgreementVersion = version;
        AgreementBy = userId;
        AgreementAt = now;
        Touch(now);
    }

    /// <summary>
    /// Turns copying on or off. Only while the agency is switched off. On needs the agreement of <paramref name="agreementVersion"/> (accepted by
    /// <paramref name="userId"/>); off marks the copies for deletion.
    /// </summary>
    public void SetCopyPictures(bool copy, string? agreementVersion, string? userId, DateTimeOffset now)
    {
        EnsureNotDeleted();
        if (Enabled) throw new DomainException("Switch the agency off before changing whether its pictures are copied.");
        if (copy == CopyPictures) return;
        if (copy)
        {
            if (string.IsNullOrWhiteSpace(agreementVersion) || agreementVersion.Length > AgreementVersionMaxLength) throw new DomainException("The copy agreement has no version.");
            if (string.IsNullOrWhiteSpace(userId) || userId.Length > UserIdLength) throw new DomainException("An agreement is accepted by a user.");
            CopyAgreementVersion = agreementVersion;
            CopyAgreementBy = userId;
            CopyAgreementAt = now;
            CopyPictures = true;
            CopyCleanupPending = false;
        }
        else
        {
            CopyPictures = false;
            CopyCleanupPending = true;
        }
        Touch(now);
    }

    public void CopyCleanupFinished(DateTimeOffset now)
    {
        if (!CopyCleanupPending) return;
        CopyCleanupPending = false;
        Touch(now);
    }

    public void Enable(DateTimeOffset now)
    {
        EnsureNotDeleted();
        if (AgreementAt is null) throw new DomainException("Accept the republishing agreement before switching the agency on.");
        if (Enabled) return;
        Enabled = true;
        TakeDownPending = false; // listings still waiting to be taken down come back with the next full read
        if (CopyPictures) CopyCleanupPending = false; // copying goes on, so the copies are kept
        Touch(now);
    }

    /// <summary>Stops reading the agency and marks its listings to be taken down.</summary>
    public void Disable(DateTimeOffset now)
    {
        if (!Enabled) return;
        Enabled = false;
        TakeDownPending = true;
        if (CopyPictures) CopyCleanupPending = true; // a switched-off agency's pictures are not kept
        Touch(now);
    }

    public void TakeDownFinished(DateTimeOffset now)
    {
        if (!TakeDownPending) return;
        TakeDownPending = false;
        Touch(now);
    }

    public void Delete(DateTimeOffset now)
    {
        if (Enabled) throw new DomainException("Switch the agency off before deleting it.");
        if (DeletedAt is not null) return;
        DeletedAt = now;
        if (CopyPictures) CopyCleanupPending = true;
        Touch(now);
    }

    public void Restore(DateTimeOffset now)
    {
        if (DeletedAt is null) return;
        DeletedAt = null;
        Touch(now);
    }

    private void EnsureNotDeleted()
    {
        if (DeletedAt is not null) throw new DomainException("The agency is deleted; restore it first.");
    }

    private void Touch(DateTimeOffset now)
    {
        UpdatedAt = now;
        if (Id != 0) Version++;
    }

    private void SetConnection(PortalAgencyDetails d)
    {
        BaseUrl = Bounded(d.BaseUrl, UrlMaxLength, "address");
        RemoteTenant = BoundedOrNull(d.RemoteTenant, RemoteTenantMaxLength, "remote tenant");
        TokenUrl = BoundedOrNull(d.TokenUrl, UrlMaxLength, "token address");
        ClientId = BoundedOrNull(d.ClientId, ClientIdMaxLength, "client id");
        Scope = BoundedOrNull(d.Scope, ScopeMaxLength, "scope");
        ListAgentUserId = Bounded(d.ListAgentUserId, UserIdLength, "agent user");
        var currency = (d.DefaultCurrency ?? "").Trim().ToUpperInvariant();
        DefaultCurrency = currency is { Length: 3 } && currency.All(char.IsAsciiLetterUpper) ? currency : throw new DomainException("The currency is a three-letter code.");
        if (TokenUrl is null) ProtectedSecret = null; // an open feed has no client
    }

    private void SetPublicData(PortalAgencyDetails d)
    {
        NameAr = Bounded(d.NameAr, NameMaxLength, "Arabic name");
        NameEn = Bounded(d.NameEn, NameMaxLength, "English name");
        Phone = BoundedOrNull(d.Phone, PhoneMaxLength, "phone");
        var site = BoundedOrNull(d.Website, UrlMaxLength, "website");
        if (site is not null && !(Uri.TryCreate(site, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(uri.UserInfo)))
            throw new DomainException("The website is an https address.");
        Website = site;
    }

    private void SetInterval(int minutes) =>
        IntervalMinutes = minutes is >= MinIntervalMinutes and <= MaxIntervalMinutes
            ? minutes
            : throw new DomainException($"The interval is {MinIntervalMinutes} minutes to {MaxIntervalMinutes / 60 / 24} days.");

    private static string CheckSlug(string? slug)
    {
        var text = (slug ?? "").Trim();
        return text.Length is >= 2 and <= SlugMaxLength && SlugPattern().IsMatch(text)
            ? text
            : throw new DomainException($"The short name is 2 to {SlugMaxLength} lowercase letters, digits or hyphens, starting with a letter or digit.");
    }

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static string Bounded(string? text, int max, string what) =>
        Blank(text) is { } t && t.Length <= max ? t : throw new DomainException($"The {what} is required (at most {max} characters).");

    private static string? BoundedOrNull(string? text, int max, string what) =>
        Blank(text) is not { } t ? null : t.Length <= max ? t : throw new DomainException($"The {what} is at most {max} characters.");

    [GeneratedRegex("^[a-z0-9][a-z0-9-]*$")]
    private static partial Regex SlugPattern();
}

/// <summary>Everything a page sets on an agency (the secret travels separately, already protected).</summary>
public sealed record PortalAgencyDetails(string Slug, string NameAr, string NameEn, string? Phone, string? Website, string BaseUrl, string? RemoteTenant,
    string? TokenUrl, string? ClientId, string? Scope, string ListAgentUserId, string DefaultCurrency, int IntervalMinutes);
