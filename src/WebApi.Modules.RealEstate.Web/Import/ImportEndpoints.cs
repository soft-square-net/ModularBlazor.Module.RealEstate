using soft.square.net.WebApi.Modules.RealEstate.UseCases.Import;

namespace soft.square.net.WebApi.Modules.RealEstate.Web.Import;

/// <summary>GET /import/sources: the import sources of the tenant and how their last runs went. Read only: sources are set in the host's configuration.</summary>
public sealed class Sources : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder import) =>
        import.MapGet("/sources", HandleAsync)
            .RequirePermission(RealEstatePermissions.Import)
            .WithName("RealEstate_GetImportSources")
            .WithSummary("The RESO import sources of the tenant: settings problems, the last run's counts, skip reasons and errors, the watermark, back-off and how many listings each source owns. No secrets.");

    private static async Task<Results<Ok<ImportReport>, ProblemHttpResult>> HandleAsync(ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetImportReportQuery(), ct)).ToOkResult();
}
