using soft.square.net.WebApi.Modules.RealEstate.UseCases.Portal;

namespace soft.square.net.WebApi.Modules.RealEstate.Web.Portal;

/// <summary>GET /portal/agencies: the agencies of the portal (the live ones, or <c>?deleted=true</c>), with how each is doing. No secrets.</summary>
public sealed class ListAgencies : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder portal) =>
        portal.MapGet("/agencies", HandleAsync)
            .RequirePermission(RealEstatePermissions.Portal)
            .WithName("RealEstate_ListPortalAgencies")
            .WithSummary("The agencies the portal reads listings from, with the state of each. The client secret is never returned (hasSecret only).");

    private static async Task<Results<Ok<IReadOnlyList<PortalAgencyDto>>, ProblemHttpResult>> HandleAsync(bool? deleted, ISender sender, CancellationToken ct) =>
        (await sender.Send(new ListPortalAgenciesQuery(deleted == true), ct)).ToOkResult();
}

public sealed class GetAgency : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder portal) =>
        portal.MapGet("/agencies/{id:int}", HandleAsync)
            .RequirePermission(RealEstatePermissions.Portal)
            .WithName("RealEstate_GetPortalAgency");

    private static async Task<Results<Ok<PortalAgencyDto>, ProblemHttpResult>> HandleAsync(int id, ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetPortalAgencyQuery(id), ct)).ToOkResult();
}

/// <summary>POST /portal/agencies: add an agency, switched off. The address must be on the host's allowed list; the secret is protected and never shown again.</summary>
public sealed class CreateAgency : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder portal) =>
        portal.MapPost("/agencies", HandleAsync)
            .RequirePermission(RealEstatePermissions.Portal)
            .WithName("RealEstate_CreatePortalAgency")
            .WithSummary("Add an agency (switched off). The address and the sign-in address must be on RealEstate:Import:AllowedHosts.");

    private static async Task<Results<Created<PortalAgencyDto>, ProblemHttpResult>> HandleAsync(PortalAgencyInput body, ISender sender, CancellationToken ct) =>
        (await sender.Send(new CreatePortalAgencyCommand(body), ct)).ToCreatedResult(a => $"/api/realestate/portal/agencies/{a.Id}");
}

/// <summary>The request body of changing an agency: the version read, and the new values.</summary>
public sealed record PortalAgencyUpdate(int Version, PortalAgencyInput Input);

public sealed class UpdateAgency : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder portal) =>
        portal.MapPut("/agencies/{id:int}", HandleAsync)
            .RequirePermission(RealEstatePermissions.Portal)
            .WithName("RealEstate_UpdatePortalAgency")
            .WithSummary("Change an agency. An empty clientSecret keeps the saved one. How it is reached changes only while it is switched off (409 otherwise).");

    private static async Task<Results<Ok<PortalAgencyDto>, ProblemHttpResult>> HandleAsync(int id, PortalAgencyUpdate body, ISender sender, CancellationToken ct) =>
        (await sender.Send(new UpdatePortalAgencyCommand(id, body.Version, body.Input), ct)).ToOkResult();
}

/// <summary>The request body of switching an agency on or off.</summary>
public sealed record PortalAgencyEnabled(int Version, bool Enabled, bool AcceptAgreement);

public sealed class SetAgencyEnabled : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder portal) =>
        portal.MapPost("/agencies/{id:int}/enabled", HandleAsync)
            .RequirePermission(RealEstatePermissions.Portal)
            .WithName("RealEstate_SetPortalAgencyEnabled")
            .WithSummary("Switch an agency on (needs the agreement accepted; it is read again from the start) or off (its listings are taken down: Expired, never deleted).");

    private static async Task<Results<Ok<PortalAgencyDto>, ProblemHttpResult>> HandleAsync(int id, PortalAgencyEnabled body, ISender sender, CancellationToken ct) =>
        (await sender.Send(new SetPortalAgencyEnabledCommand(id, body.Version, body.Enabled, body.AcceptAgreement), ct)).ToOkResult();
}

/// <summary>The request body of turning the copying of an agency's photos on or off.</summary>
public sealed record PortalAgencyCopyPictures(int Version, bool CopyPictures, bool AcceptCopyAgreement);

public sealed class SetAgencyCopyPictures : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder portal) =>
        portal.MapPost("/agencies/{id:int}/copy-pictures", HandleAsync)
            .RequirePermission(RealEstatePermissions.Portal)
            .WithName("RealEstate_SetPortalAgencyCopyPictures")
            .WithSummary("Turn the portal's own copies of an agency's photos on (needs the copy agreement; only while the agency is switched off) or off (the copies are deleted and the listings show the agency's pictures again).");

    private static async Task<Results<Ok<PortalAgencyDto>, ProblemHttpResult>> HandleAsync(int id, PortalAgencyCopyPictures body, ISender sender, CancellationToken ct) =>
        (await sender.Send(new SetPortalAgencyCopyPicturesCommand(id, body.Version, body.CopyPictures, body.AcceptCopyAgreement), ct)).ToOkResult();
}

public sealed class TestAgency : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder portal) =>
        portal.MapPost("/agencies/{id:int}/test", HandleAsync)
            .RequirePermission(RealEstatePermissions.Portal)
            .WithName("RealEstate_TestPortalAgency")
            .WithSummary("Try an agency without writing anything: sign in, read the first page and map its first record. The answer says what is wrong in words.");

    private static async Task<Results<Ok<PortalAgencyTestResult>, ProblemHttpResult>> HandleAsync(int id, ISender sender, CancellationToken ct) =>
        (await sender.Send(new TestPortalAgencyCommand(id), ct)).ToOkResult();
}

public sealed class DeleteAgency : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder portal) =>
        portal.MapDelete("/agencies/{id:int}", HandleAsync)
            .RequirePermission(RealEstatePermissions.Portal)
            .WithName("RealEstate_DeletePortalAgency")
            .WithSummary("Delete an agency that is switched off: it is hidden and never read, its listings stay taken down. It can be restored. 204.");

    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(int id, int version, ISender sender, CancellationToken ct) =>
        (await sender.Send(new DeletePortalAgencyCommand(id, version), ct)).ToNoContentResult();
}

public sealed class RestoreAgency : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder portal) =>
        portal.MapPost("/agencies/{id:int}/restore", HandleAsync)
            .RequirePermission(RealEstatePermissions.Portal)
            .WithName("RealEstate_RestorePortalAgency")
            .WithSummary("Bring a deleted agency back, switched off.");

    private static async Task<Results<Ok<PortalAgencyDto>, ProblemHttpResult>> HandleAsync(int id, int version, ISender sender, CancellationToken ct) =>
        (await sender.Send(new RestorePortalAgencyCommand(id, version), ct)).ToOkResult();
}

/// <summary>The republishing agreement staff confirm for an agency, in a language.</summary>
public sealed record PortalAgreementDto(string Version, string Language, string Text);

public sealed class GetAgreement : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder portal) =>
        portal.MapGet("/agreement", (string? language) =>
                TypedResults.Ok(new PortalAgreementDto(PortalAgreement.Version, string.Equals(language, "ar", StringComparison.OrdinalIgnoreCase) ? "ar" : "en", PortalAgreement.For(language))))
            .RequirePermission(RealEstatePermissions.Portal)
            .WithName("RealEstate_GetPortalAgreement");
}

public sealed class GetCopyAgreement : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder portal) =>
        portal.MapGet("/agreement/copies", (string? language) =>
                TypedResults.Ok(new PortalAgreementDto(PortalAgreement.CopyVersion, string.Equals(language, "ar", StringComparison.OrdinalIgnoreCase) ? "ar" : "en", PortalAgreement.ForCopies(language))))
            .RequirePermission(RealEstatePermissions.Portal)
            .WithName("RealEstate_GetPortalCopyAgreement");
}

/// <summary>GET /portal/duplicates: groups of listings of different agencies that look like the same property (a heuristic; nothing is hidden by it).</summary>
public sealed class ListDuplicates : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder portal) =>
        portal.MapGet("/duplicates", HandleAsync)
            .RequirePermission(RealEstatePermissions.Portal)
            .WithName("RealEstate_ListPossibleDuplicates")
            .WithSummary("Possible duplicates among the agencies' on-market listings: same purpose, type and city, area within 3%, price within 5%, and within 100 m when both have coordinates. A heuristic for staff.");

    private static async Task<Results<Ok<IReadOnlyList<DuplicateGroup>>, ProblemHttpResult>> HandleAsync(ISender sender, CancellationToken ct) =>
        (await sender.Send(new ListPossibleDuplicatesQuery(), ct)).ToOkResult();
}

/// <summary>The request body of hiding a listing on the portal or showing it again.</summary>
public sealed record ListingHidden(int Version, bool Hidden, string? Note);

public sealed class SetListingHidden : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder portal) =>
        portal.MapPost("/listings/{id:int}/hidden", HandleAsync)
            .RequirePermission(RealEstatePermissions.Portal)
            .WithName("RealEstate_SetListingPortalHidden")
            .WithSummary("Hide an imported listing on the portal (off every public page, feed and the RESO endpoint) or show it again. The agency's own data is not touched.");

    private static async Task<Results<Ok<DuplicateEntry>, ProblemHttpResult>> HandleAsync(int id, ListingHidden body, ISender sender, CancellationToken ct) =>
        (await sender.Send(new SetListingPortalHiddenCommand(id, body.Version, body.Hidden, body.Note), ct)).ToOkResult();
}
