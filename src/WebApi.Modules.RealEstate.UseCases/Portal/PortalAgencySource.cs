using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Modules.RealEstate.Core.PortalAgencyAggregate;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Import;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Portal;

/// <summary>Turns a registry agency into the settings the importer reads, and says what is wrong with them.</summary>
public static class PortalAgencySource
{
    public const string SecretPurpose = "soft.square.net.RealEstate.PortalAgencySecrets.v1";

    /// <summary>A secret protected for one tenant and one agency cannot be read for another.</summary>
    public static SecretScope ScopeOf(string tenantId, string slug) => new(SecretPurpose, tenantId, slug);

    /// <summary>The importer's settings for <paramref name="agency"/>, with <paramref name="secret"/> as the client secret. Private addresses are never allowed for a registry agency.</summary>
    public static ImportSourceOptions ToOptions(PortalAgency agency, string tenantId, string? secret) => new()
    {
        Enabled = agency.Enabled,
        BaseUrl = agency.BaseUrl,
        TokenUrl = agency.TokenUrl,
        ClientId = agency.ClientId,
        ClientSecret = secret,
        Scope = agency.Scope,
        Tenant = tenantId,
        RemoteTenant = agency.RemoteTenant,
        ListAgentUserId = agency.ListAgentUserId,
        DefaultCurrency = agency.DefaultCurrency,
        IntervalMinutes = agency.IntervalMinutes,
        AllowPrivateAddresses = false
    };

    /// <summary>The settings to read the agency with now, or null with the reason in <paramref name="problem"/> (not allowed, the secret cannot be read, a setting is wrong).</summary>
    public static ImportSourceOptions? TryBuild(PortalAgency agency, string tenantId, ISecretProtector protector, IEnumerable<string> allowedHosts, out string? problem)
    {
        string? secret = null;
        if (agency.HasSecret && !protector.TryUnprotect(ScopeOf(tenantId, agency.Slug), agency.ProtectedSecret!, out secret))
        {
            problem = "The saved client secret cannot be read; enter it again.";
            return null;
        }
        var options = ToOptions(agency, tenantId, secret);
        problem = ProblemOf(options, allowedHosts);
        return problem is null ? options : null;
    }

    /// <summary>
    /// The address an enquiry about the agency's listing is posted to: the module's public lead endpoint next to its RESO endpoint
    /// (<c>…/api/realestate/reso</c> becomes <c>…/api/realestate/public/leads</c>). Null, with the reason, for an address that does not end in <c>/reso</c> (an
    /// agency that is not another instance of this module cannot be sent an enquiry) or that is not on the allow-list.
    /// </summary>
    public static Uri? LeadsUrl(PortalAgency agency, IEnumerable<string> allowedHosts, out string? problem)
    {
        problem = null;
        if (!Uri.TryCreate(agency.BaseUrl, UriKind.Absolute, out var root) || root.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(root.Query))
        {
            problem = "The agency's address is not an https address.";
            return null;
        }
        if (!HostAllowList.Allows(agency.BaseUrl, allowedHosts))
        {
            problem = "The agency's address is not on this host's list of allowed hosts (RealEstate:Import:AllowedHosts).";
            return null;
        }
        var path = root.AbsolutePath.TrimEnd('/');
        if (!path.EndsWith("/reso", StringComparison.OrdinalIgnoreCase))
        {
            problem = "Enquiries can only be passed to an agency whose address ends in /reso (another instance of this module).";
            return null;
        }
        return new UriBuilder(root) { Path = path[..^"/reso".Length] + "/public/leads", Query = "" }.Uri;
    }

    /// <summary>What is wrong with the settings, or null: the importer's own rules, plus the host allow-list for the address and the token address.</summary>
    public static string? ProblemOf(ImportSourceOptions options, IEnumerable<string> allowedHosts)
    {
        var hosts = allowedHosts as IReadOnlyCollection<string> ?? allowedHosts.ToList();
        if (options.Problem() is { } problem) return problem;
        if (!HostAllowList.Allows(options.BaseUrl, hosts)) return "The agency's address is not on this host's list of allowed hosts (RealEstate:Import:AllowedHosts).";
        if (!string.IsNullOrWhiteSpace(options.TokenUrl) && !HostAllowList.Allows(options.TokenUrl, hosts)) return "The sign-in address is not on this host's list of allowed hosts (RealEstate:Import:AllowedHosts).";
        return null;
    }
}
