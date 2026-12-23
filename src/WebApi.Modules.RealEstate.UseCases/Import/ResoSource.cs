using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Reso;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Import;

/// <summary>The source could not be read; the message is safe to store and show (no body, no secret).</summary>
public sealed class ImportSourceException(string message) : Exception(message);

/// <summary>Where records come from. The runner only knows this, so tests give it a fake.</summary>
public interface IResoSource : IDisposable
{
    /// <summary>The <c>Property</c> records modified at or after <paramref name="since"/> (all of them when null), oldest first, as the source serves them.</summary>
    IAsyncEnumerable<JsonObject> PullAsync(DateTimeOffset? since, CancellationToken ct);

    /// <summary>The key of every listing the source serves now. Throws when the list cannot be read completely (never a partial list).</summary>
    IAsyncEnumerable<string> PullKeysAsync(CancellationToken ct);

    /// <summary>One record by its key (with its media), or null when the source does not serve it.</summary>
    Task<JsonObject?> GetAsync(string key, CancellationToken ct);
}

public interface IResoSourceFactory
{
    IResoSource Create(string name, ImportSourceOptions options);
}

/// <summary>
/// Reads a RESO Web API over https: signs in with client credentials when a token address is set, asks for what changed
/// (<c>$filter=ModificationTimestamp ge ...&amp;$orderby=ModificationTimestamp</c>) and follows <c>@odata.nextLink</c>. A link to another host,
/// a response over <see cref="ImportSourceOptions.MaxResponseBytes"/>, a request over <see cref="ImportSourceOptions.RequestTimeout"/> or more than
/// <see cref="ImportSourceOptions.MaxPages"/> pages / <see cref="ImportSourceOptions.MaxListingsPerRun"/> records ends the pull. The records come ordered,
/// so a pull that stops early is a clean prefix: the next run continues from where this one got to.
/// </summary>
public sealed class ResoHttpSource(HttpClient http, ImportSourceOptions options, TimeProvider clock) : IResoSource
{
    public void Dispose() => http.Dispose();

    private string? _token;
    private DateTimeOffset _tokenUntil;

    private Uri Root => new(options.BaseUrl.TrimEnd('/') + "/");

    public IAsyncEnumerable<JsonObject> PullAsync(DateTimeOffset? since, CancellationToken ct) =>
        PagesAsync(new Uri(Root, "Property?$expand=Media&$orderby=ModificationTimestamp&$top=" + ImportSourceOptions.PageSize
            + (since is { } from ? "&$filter=" + Uri.EscapeDataString("ModificationTimestamp ge " + ResoModel.Stamp(from)) : "")), partialIsFine: true, ct);

    /// <summary>Only the keys: a pull that would be cut short by a limit fails instead, because a partial list would take listings down that are still served.</summary>
    public async IAsyncEnumerable<string> PullKeysAsync([EnumeratorCancellation] CancellationToken ct)
    {
        await foreach (var record in PagesAsync(new Uri(Root, "Property?$select=ListingKey&$orderby=ListingKey&$top=" + ImportSourceOptions.PageSize), partialIsFine: false, ct))
            if (record["ListingKey"] is JsonValue v && v.ToString() is { Length: > 0 and <= Core.ImportAggregate.ImportedListing.SourceKeyLength } key)
                yield return key;
    }

    public async Task<JsonObject?> GetAsync(string key, CancellationToken ct)
    {
        var filter = "ListingKey eq '" + key.Replace("'", "''") + "'";
        var url = new Uri(Root, "Property?$expand=Media&$top=1&$filter=" + Uri.EscapeDataString(filter));
        var body = await GetJsonAsync(url, ct);
        return body["value"] is JsonArray { Count: > 0 } items ? items[0] as JsonObject : null;
    }

    private async IAsyncEnumerable<JsonObject> PagesAsync(Uri url, bool partialIsFine, [EnumeratorCancellation] CancellationToken ct)
    {
        var root = Root;
        var count = 0;
        for (var page = 0; page < ImportSourceOptions.MaxPages; page++)
        {
            var body = await GetJsonAsync(url, ct);
            if (body["value"] is not JsonArray items) throw new ImportSourceException("The source's answer has no value list.");
            foreach (var item in items)
            {
                if (item is not JsonObject record) continue;
                if (++count > ImportSourceOptions.MaxListingsPerRun)
                {
                    if (partialIsFine) yield break;
                    throw new ImportSourceException("The source has more listings than one pass reads; nothing is taken down.");
                }
                yield return record;
            }
            if (body["@odata.nextLink"] is not JsonValue link || !link.TryGetValue<string>(out var next) || string.IsNullOrWhiteSpace(next)) yield break;
            url = SameHost(root, next);
        }
        if (!partialIsFine) throw new ImportSourceException("The source has more pages than one pass reads; nothing is taken down.");
    }

    /// <summary>A next link must stay on the source's own host and port (relative links are read against the service root).</summary>
    internal static Uri SameHost(Uri root, string link)
    {
        if (!Uri.TryCreate(root, link, out var uri) || uri.Scheme != Uri.UriSchemeHttps || !string.Equals(uri.Authority, root.Authority, StringComparison.OrdinalIgnoreCase)
            || !uri.AbsolutePath.StartsWith(root.AbsolutePath, StringComparison.Ordinal))
            throw new ImportSourceException("The source sent a link to another place; the pull stops.");
        return uri;
    }

    private async Task<JsonObject> GetJsonAsync(Uri url, CancellationToken ct, bool retried = false)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (!string.IsNullOrWhiteSpace(options.RemoteTenant)) request.Headers.Add("X-Tenant", options.RemoteTenant);
        if (await TokenAsync(ct) is { } token) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(ImportSourceOptions.RequestTimeout);
        try
        {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (response.StatusCode == HttpStatusCode.Unauthorized && !retried && _token is not null)
            {
                _token = null; // it may have been revoked or expired early: sign in once more
                return await GetJsonAsync(url, ct, retried: true);
            }
            if ((int)response.StatusCode is >= 300 and < 400) throw new ImportSourceException("The source redirected the request; redirects are not followed.");
            if (!response.IsSuccessStatusCode) throw new ImportSourceException($"The source answered HTTP {(int)response.StatusCode}.");
            return await ReadObjectAsync(response, timeout.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new ImportSourceException("The source did not answer in time."); }
        catch (HttpRequestException e) { throw new ImportSourceException("The source could not be reached: " + (e.InnerException?.Message ?? e.Message)); }
    }

    private async Task<string?> TokenAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(options.TokenUrl)) return null;
        if (_token is not null && clock.GetUtcNow() < _tokenUntil) return _token;

        using var request = new HttpRequestMessage(HttpMethod.Post, options.TokenUrl)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_id"] = options.ClientId!,
                ["client_secret"] = options.ClientSecret!,
                ["scope"] = options.Scope ?? ""
            }.Where(p => p.Value.Length > 0 || p.Key != "scope"))
        };
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(ImportSourceOptions.RequestTimeout);
        try
        {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode) throw new ImportSourceException($"Signing in to the source failed (HTTP {(int)response.StatusCode}).");
            var body = await ReadObjectAsync(response, timeout.Token);
            _token = body["access_token"]?.GetValue<string>();
            if (string.IsNullOrWhiteSpace(_token)) throw new ImportSourceException("The source's sign-in answered without a token.");
            var seconds = body["expires_in"] is JsonValue v && v.TryGetValue<int>(out var s) ? s : 300;
            _tokenUntil = clock.GetUtcNow().AddSeconds(Math.Max(seconds - 60, 10));
            return _token;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new ImportSourceException("The source's sign-in did not answer in time."); }
        catch (HttpRequestException e) { throw new ImportSourceException("The source's sign-in could not be reached: " + (e.InnerException?.Message ?? e.Message)); }
    }

    /// <summary>Reads a JSON object, never more than <see cref="ImportSourceOptions.MaxResponseBytes"/>.</summary>
    private static async Task<JsonObject> ReadObjectAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.Content.Headers.ContentLength > ImportSourceOptions.MaxResponseBytes) throw new ImportSourceException("The source's answer is too large.");
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int read;
        while ((read = await stream.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > ImportSourceOptions.MaxResponseBytes) throw new ImportSourceException("The source's answer is too large.");
            buffer.Write(chunk, 0, read);
        }
        try { return JsonNode.Parse(buffer.ToArray()) as JsonObject ?? throw new ImportSourceException("The source's answer is not a JSON object."); }
        catch (JsonException) { throw new ImportSourceException("The source's answer is not JSON."); }
    }
}

/// <summary>
/// Makes the real source: a client that never follows redirects and connects only to public addresses (the check happens on the address actually
/// connected to, so a name that changes its answer between the check and the connection gets nothing through).
/// </summary>
public sealed class ResoSourceFactory(TimeProvider clock) : IResoSourceFactory
{
    public IResoSource Create(string name, ImportSourceOptions options) =>
        new ResoHttpSource(new HttpClient(CreateHandler(options.AllowPrivateAddresses), disposeHandler: true) { Timeout = Timeout.InfiniteTimeSpan }, options, clock);

    /// <summary>The handler every outgoing call of the module uses: no redirects, no cookies, and only public addresses unless <paramref name="allowPrivate"/>.</summary>
    public static SocketsHttpHandler CreateHandler(bool allowPrivate)
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            ConnectTimeout = TimeSpan.FromSeconds(10),
            ConnectCallback = async (context, ct) =>
            {
                var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, ct);
                var allowed = addresses.Where(a => allowPrivate || AddressRules.IsPublic(a)).ToArray();
                if (allowed.Length == 0) throw new HttpRequestException("the address is not a public one");
                var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                try
                {
                    await socket.ConnectAsync(allowed, context.DnsEndPoint.Port, ct);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch { socket.Dispose(); throw; }
            }
        };
        return handler;
    }
}
