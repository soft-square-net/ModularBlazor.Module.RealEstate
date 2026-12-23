namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Import;

/// <summary>
/// The import sources, from the host's configuration (section <c>RealEstate:Import</c>), never from a page: the address a source is read from
/// cannot be changed by a user, and the secret is not in a repo or in the module's settings. See <c>docs/t7-reso-importer-plan.md</c>.
/// </summary>
public sealed class ImportOptions
{
    /// <summary>Sources by name (the name is stored with every imported listing, and shown as "Listed by ...").</summary>
    public Dictionary<string, ImportSourceOptions> Sources { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The host names an agency of the portal registry may be read from (<c>example.com</c>, or <c>*.example.com</c> for any subdomain). Empty: no registry
    /// agency may be read at all. A page can enter an address, so this list, which only the host's configuration sets, is what keeps the importer from being
    /// pointed anywhere.
    /// </summary>
    public List<string> AllowedHosts { get; set; } = [];

    /// <summary>Limits of the picture copy (phase P5), section <c>RealEstate:Import:Pictures</c>.</summary>
    public PictureOptions Pictures { get; set; } = new();
}

/// <summary>What one picture copy pass may do. A picture over a limit is skipped for good, never retried.</summary>
public sealed class PictureOptions
{
    /// <summary>Largest picture taken, in bytes (default 10 MB).</summary>
    public long MaxFileBytes { get; set; } = 10L * 1024 * 1024;

    /// <summary>Most bytes one pass of one agency downloads (default 200 MB); the rest is left for the next pass.</summary>
    public long PassBudgetBytes { get; set; } = 200L * 1024 * 1024;

    /// <summary>How many listings one pass looks at.</summary>
    public int ListingsPerPass { get; set; } = 25;

    /// <summary>How long one picture may take to download, in seconds.</summary>
    public int FetchTimeoutSeconds { get; set; } = 20;
}

/// <summary>One RESO Web API this module reads listings from, for one tenant.</summary>
public sealed class ImportSourceOptions
{
    public const int MaxPages = 50;
    public const int MaxListingsPerRun = 10_000;
    public const int PageSize = 200;
    public const int MaxResponseBytes = 5 * 1024 * 1024;
    public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(30);

    /// <summary>Nothing is read from a source until this is true, on purpose: republishing someone's listings is a licence the tenant has to have.</summary>
    public bool Enabled { get; set; }

    /// <summary>The service root of the source's RESO Web API (https), for example <c>https://mls.example.com/reso</c>.</summary>
    public string BaseUrl { get; set; } = "";

    /// <summary>The OAuth2 token endpoint (client credentials); empty for an open feed.</summary>
    public string? TokenUrl { get; set; }
    public string? ClientId { get; set; }
    public string? ClientSecret { get; set; }
    public string? Scope { get; set; }

    /// <summary>The id of the tenant the listings are written to.</summary>
    public string Tenant { get; set; } = "";

    /// <summary>Sent as <c>X-Tenant</c> to the source, for a source that is another instance of this platform (it picks its tenant that way). Empty: not sent.</summary>
    public string? RemoteTenant { get; set; }

    /// <summary>The user (of the tenant) every imported listing belongs to. The source's own agents are not imported.</summary>
    public string ListAgentUserId { get; set; } = "";

    /// <summary>The currency of records that do not say (RESO's Property has no currency field of its own).</summary>
    public string DefaultCurrency { get; set; } = "EGP";

    /// <summary>How often the source is read, in hours (1 to 168).</summary>
    public int IntervalHours { get; set; } = 6;

    /// <summary>Allows a source that resolves to a private or loopback address (a source inside the same network, or a test). Off by default.</summary>
    public bool AllowPrivateAddresses { get; set; }

    /// <summary>Set for a registry agency (15 minutes to 7 days); replaces <see cref="IntervalHours"/> when given.</summary>
    public int? IntervalMinutes { get; set; }

    public TimeSpan Interval => IntervalMinutes is { } minutes ? TimeSpan.FromMinutes(Math.Clamp(minutes, 15, 7 * 24 * 60)) : TimeSpan.FromHours(Math.Clamp(IntervalHours, 1, 168));

    /// <summary>What is wrong with the settings, or null when they can be used.</summary>
    public string? Problem()
    {
        if (!IsHttps(BaseUrl, out var root) || !string.IsNullOrEmpty(root!.Query)) return "BaseUrl must be an https address without a query.";
        if (!string.IsNullOrWhiteSpace(TokenUrl))
        {
            if (!IsHttps(TokenUrl, out _)) return "TokenUrl must be an https address.";
            if (string.IsNullOrWhiteSpace(ClientId) || string.IsNullOrWhiteSpace(ClientSecret)) return "A TokenUrl needs ClientId and ClientSecret.";
        }
        if (string.IsNullOrWhiteSpace(Tenant)) return "Tenant is missing.";
        if (string.IsNullOrWhiteSpace(ListAgentUserId) || ListAgentUserId.Length > 128) return "ListAgentUserId is missing.";
        if (DefaultCurrency is not { Length: 3 }) return "DefaultCurrency is a three-letter code.";
        return null;
    }

    private static bool IsHttps(string? text, out Uri? uri)
    {
        uri = null;
        return Uri.TryCreate(text, UriKind.Absolute, out var parsed) && (uri = parsed).Scheme == Uri.UriSchemeHttps && parsed.Host.Length > 0 && string.IsNullOrEmpty(parsed.UserInfo);
    }
}
