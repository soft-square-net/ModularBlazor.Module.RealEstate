using System.Net;
using System.Net.Http.Json;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Import;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Leads;

/// <summary>An enquiry as it is passed to the agency: what the visitor typed, the agency's own key of the listing, and where it comes from.</summary>
public sealed record ForwardedLead(Guid ListingKey, string Name, string? Phone, string? Email, string? Message, string Language, string From, string ConsentText);

/// <summary>What the agency answered: accepted, or not, and whether trying again could help.</summary>
public sealed record LeadSendResult(bool Accepted, bool Permanent, string? Error)
{
    public static readonly LeadSendResult Ok = new(true, false, null);
    public static LeadSendResult Retry(string error) => new(false, false, error);
    public static LeadSendResult Refused(string error) => new(false, true, error);
}

/// <summary>Where a forwarded enquiry is posted. The forwarder only knows this, so tests give it a fake.</summary>
public interface ILeadSink
{
    Task<LeadSendResult> SendAsync(Uri url, string? remoteTenant, ForwardedLead lead, CancellationToken ct);
}

/// <summary>
/// Posts the enquiry to the agency's public lead endpoint (<c>POST …/public/leads</c>, anonymous, so no token is sent): https only, no redirects, public
/// addresses only, 20 seconds at most, and the answer is read for its status code alone (its body is never stored or shown).
/// </summary>
public sealed class HttpLeadSink : ILeadSink
{
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    public async Task<LeadSendResult> SendAsync(Uri url, string? remoteTenant, ForwardedLead lead, CancellationToken ct)
    {
        if (url.Scheme != Uri.UriSchemeHttps) return LeadSendResult.Refused("The agency's address is not https.");
        using var http = new HttpClient(ResoSourceFactory.CreateHandler(allowPrivate: false), disposeHandler: true) { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(new
            {
                listingKey = lead.ListingKey, name = lead.Name, phone = lead.Phone, email = lead.Email, message = lead.Message, language = lead.Language,
                consent = true, forwardedFrom = lead.From, forwardedConsent = lead.ConsentText
            })
        };
        if (!string.IsNullOrWhiteSpace(remoteTenant)) request.Headers.Add("X-Tenant", remoteTenant);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(Timeout);
        try
        {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            var code = (int)response.StatusCode;
            return code switch
            {
                >= 200 and < 300 => LeadSendResult.Ok,
                >= 300 and < 400 => LeadSendResult.Refused("The agency redirected the request; redirects are not followed."),
                404 => LeadSendResult.Refused("The agency no longer lists this property."),
                400 or 422 => LeadSendResult.Refused("The agency did not accept the enquiry as valid."),
                401 or 403 => LeadSendResult.Refused("The agency does not accept enquiries from this site."),
                408 or 429 => LeadSendResult.Retry($"The agency is busy (HTTP {code})."),
                _ when code >= 500 => LeadSendResult.Retry($"The agency had an error (HTTP {code})."),
                _ => LeadSendResult.Refused($"The agency answered HTTP {code}.")
            };
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return LeadSendResult.Retry("The agency did not answer in time."); }
        catch (HttpRequestException e) { return LeadSendResult.Retry("The agency could not be reached: " + (e.InnerException?.Message ?? e.Message)); }
    }
}
