using System.Net.Http.Headers;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Import;

/// <summary>What fetching one picture gave: its bytes, or why not. <see cref="Final"/> means asking again will not help (too big).</summary>
public sealed record PictureFetch(byte[]? Bytes, string? Problem = null, bool Final = false)
{
    public bool Ok => Bytes is not null;
}

/// <summary>Downloads one picture of an agency's own server.</summary>
public interface IPictureFetcher
{
    Task<PictureFetch> FetchAsync(Uri url, long maxBytes, TimeSpan timeout, CancellationToken ct);
}

/// <summary>
/// The real fetcher: https only, public addresses only (the module's outgoing-call handler checks every address a call or a redirect connects to, so
/// a picture address cannot point at the portal's own network), at most 3 redirects, no cookies, nothing of the portal sent (no sign-in, no referrer).
/// The body is read up to <c>maxBytes</c> and dropped beyond it.
/// </summary>
public sealed class HttpPictureFetcher : IPictureFetcher, IDisposable
{
    private readonly HttpClient _client;

    public HttpPictureFetcher()
    {
        var handler = ResoSourceFactory.CreateHandler(allowPrivate: false);
        handler.AllowAutoRedirect = true;
        handler.MaxAutomaticRedirections = 3;
        _client = new HttpClient(handler, disposeHandler: true) { Timeout = Timeout.InfiniteTimeSpan };
        _client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("RealEstatePortal", "1.0"));
        _client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("image/*"));
    }

    public async Task<PictureFetch> FetchAsync(Uri url, long maxBytes, TimeSpan timeout, CancellationToken ct)
    {
        if (url.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(url.UserInfo)) return new(null, "not an https address", Final: true);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(timeout);
        try
        {
            using var response = await _client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            if (!response.IsSuccessStatusCode) return new(null, $"the server answered {(int)response.StatusCode}", Final: (int)response.StatusCode is 404 or 410);
            if (response.Content.Headers.ContentLength is { } length && length > maxBytes) return new(null, "the picture is too big", Final: true);
            await using var body = await response.Content.ReadAsStreamAsync(limit.Token);
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = await body.ReadAsync(chunk, limit.Token)) > 0)
            {
                if (buffer.Length + read > maxBytes) return new(null, "the picture is too big", Final: true);
                buffer.Write(chunk, 0, read);
            }
            return buffer.Length == 0 ? new(null, "the picture is empty") : new(buffer.ToArray());
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or OperationCanceledException && !ct.IsCancellationRequested)
        {
            return new(null, e is HttpRequestException ? "the server could not be reached" : "the download took too long");
        }
    }

    public void Dispose() => _client.Dispose();
}
