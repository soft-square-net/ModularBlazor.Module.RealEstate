namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Import;

/// <summary>The host names an address may point to: exact (<c>example.com</c>) or any subdomain (<c>*.example.com</c>, not the bare domain). Case does not matter, the port is ignored.</summary>
public static class HostAllowList
{
    /// <summary>True when the address is an absolute URL whose host matches one of the patterns. Nothing matches an empty list.</summary>
    public static bool Allows(string? address, IEnumerable<string> patterns)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Host.Length == 0) return false;
        var host = uri.IdnHost.ToLowerInvariant();
        foreach (var raw in patterns)
        {
            var pattern = (raw ?? "").Trim().ToLowerInvariant();
            if (pattern.Length == 0) continue;
            if (pattern.StartsWith("*.", StringComparison.Ordinal))
            {
                var suffix = pattern[1..]; // ".example.com"
                if (suffix.Length > 1 && host.Length > suffix.Length && host.EndsWith(suffix, StringComparison.Ordinal)) return true;
            }
            else if (host == pattern) return true;
        }
        return false;
    }
}
