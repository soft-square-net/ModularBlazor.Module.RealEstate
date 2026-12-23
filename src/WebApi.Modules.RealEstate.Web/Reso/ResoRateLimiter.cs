using System.Collections.Concurrent;

namespace soft.square.net.WebApi.Modules.RealEstate.Web.Reso;

/// <summary>
/// A per-client request counter for the RESO routes: a fixed one-minute window per client address. It lives in this process, so with
/// several instances behind a balancer each one counts for itself (the effective limit is then up to limit x instances); a shared
/// limiter is a gateway job. The client address is what the host reports (behind a gateway, the host must read the forwarded address).
/// </summary>
public sealed class ResoRateLimiter(TimeProvider clock)
{
    private const int MaxClients = 10_000;
    private readonly ConcurrentDictionary<string, Window> _windows = new();
    private readonly object _gate = new();

    private sealed record Window(long Minute, int Used);

    /// <summary>Takes <paramref name="cost"/> requests from the client's allowance; false (and the seconds to wait) when it is used up.</summary>
    public bool TryTake(string client, int cost, int limit, out int retryAfterSeconds)
    {
        var now = clock.GetUtcNow().ToUnixTimeSeconds();
        var minute = now / 60;
        retryAfterSeconds = (int)(((minute + 1) * 60) - now);
        if (limit <= 0) return true; // off
        lock (_gate)
        {
            if (_windows.Count > MaxClients)
                foreach (var old in _windows.Where(w => w.Value.Minute < minute).Select(w => w.Key).ToList()) _windows.TryRemove(old, out _);
            var current = _windows.TryGetValue(client, out var w) && w.Minute == minute ? w.Used : 0;
            if (current + cost > limit) return false;
            _windows[client] = new Window(minute, current + cost);
            return true;
        }
    }
}
