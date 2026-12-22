using soft.square.net.WebApi.Modules.RealEstate.UseCases.Public;

namespace soft.square.net.WebApi.Modules.RealEstate.Web.Public;

/// <summary>
/// The anonymous public API, under <c>/public</c> (tenant from the host or <c>X-Tenant</c>): one endpoint that answers Module.Site's
/// "module pages" contract (<c>Site:ModulePages:realestate:Api = api/realestate/public/pages</c>). Only listings that are on the market;
/// a draft, sold or unknown listing is a 404. <c>no-store</c>: Site decides what to cache.
/// </summary>
public static class PublicEndpoints
{
    public static void Map(IEndpointRouteBuilder pub) =>
        pub.MapGet("/pages", async (HttpContext http, ISender sender, CancellationToken ct, string? lang = null, string? @base = null, string? path = null, int page = 1, string? query = null) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                return (await sender.Send(new GetPublicPageQuery(lang, @base, path, page, query), ct)).ToOkResult();
            })
            .AllowAnonymous().WithName("RealEstate_PublicPage").WithSummary("A public page (the search, or one listing on the market) for Module.Site's module pages.");
}
