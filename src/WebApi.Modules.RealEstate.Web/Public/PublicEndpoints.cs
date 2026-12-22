using soft.square.net.WebApi.Modules.RealEstate.UseCases.Leads;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Public;

namespace soft.square.net.WebApi.Modules.RealEstate.Web.Public;

/// <summary>
/// The anonymous public API, under <c>/public</c> (tenant from the host or <c>X-Tenant</c>): one endpoint that answers Module.Site's
/// "module pages" contract (<c>Site:ModulePages:realestate:Api = api/realestate/public/pages</c>). Only listings that are on the market;
/// a draft, sold or unknown listing is a 404. <c>no-store</c>: Site decides what to cache.
/// </summary>
public static class PublicEndpoints
{
    public static void Map(IEndpointRouteBuilder pub)
    {
        pub.MapGet("/pages", async (HttpContext http, ISender sender, CancellationToken ct, string? lang = null, string? @base = null, string? path = null, int page = 1, string? query = null) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                return (await sender.Send(new GetPublicPageQuery(lang, @base, path, page, query), ct)).ToOkResult();
            })
            .AllowAnonymous().WithName("RealEstate_PublicPage").WithSummary("A public page (the search, or one listing on the market) for Module.Site's module pages.");

        pub.MapPost("/pages", async (HttpContext http, PagePost body, ISender sender, CancellationToken ct, string? lang = null, string? @base = null, string? path = null) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                return (await sender.Send(new PostPublicFormCommand(lang, @base, path, body.Fields), ct)).ToOkResult();
            })
            .AllowAnonymous().WithName("RealEstate_PublicPagePost")
            .WithSummary("A form posted to a public page, forwarded by Module.Site (the enquiry form of a listing); answers the page to show.");

        pub.MapGet("/lead-consent", async (ISender sender, CancellationToken ct, string? lang = null) => (await sender.Send(new GetLeadConsentQuery(lang), ct)).ToOkResult())
            .AllowAnonymous().WithName("RealEstate_LeadConsent").WithSummary("The consent text a visitor accepts before sending an enquiry, in their language.");

        pub.MapPost("/leads", async (HttpContext http, LeadRequest body, ISender sender, CancellationToken ct) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                return (await sender.Send(new SubmitLeadCommand(body.ListingKey, body.Name, body.Phone, body.Email, body.Message, body.Language, body.Consent, body.Website), ct)).ToOkResult();
            })
            .AllowAnonymous().WithName("RealEstate_SubmitLead")
            .WithSummary("A visitor's enquiry about a listing on the market (needs the consent box ticked; 503 when too many came in this hour).");
    }
}

/// <summary>What a visitor sends: the listing's public key, who they are, how to answer, and consent. <c>Website</c> is a honeypot: leave it empty.</summary>
public sealed record LeadRequest(Guid ListingKey, string? Name, string? Phone, string? Email, string? Message, string? Language, bool Consent, string? Website = null);

/// <summary>What Module.Site forwards from a posted form: the fields as the reader sent them (and nothing of the reader's request).</summary>
public sealed record PagePost(Dictionary<string, string>? Fields);
