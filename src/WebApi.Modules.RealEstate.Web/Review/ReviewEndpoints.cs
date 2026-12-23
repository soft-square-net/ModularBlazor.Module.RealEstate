using soft.square.net.WebApi.Contracts.Runs;
using soft.square.net.WebApi.Contracts.Workflows;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Review;

namespace soft.square.net.WebApi.Modules.RealEstate.Web.Review;

/// <summary>
/// The routes the workflow engine of the domain <c>realestate</c> calls, under <c>/workflow/listings</c>: the confirm route of each event,
/// the approvers route and one route per decision. The permission is the first gate (it is held by the domain's service client only,
/// per tenant); the platform's guards make the real checks. They are left out of the OpenAPI document: no browser calls them.
/// </summary>
public static class ReviewEndpoints
{
    public static void Map(IEndpointRouteBuilder app, IEndpointRouteBuilder root)
    {
        foreach (var action in ReviewWorkflow.Decisions)
            app.MapPost($"/{{id}}/{action}", (string id, WorkflowCommandEnvelope command, WorkflowCommandGuard guard, ReviewWorkflowService service, CancellationToken ct) =>
                    service.DecideAsync(RealEstateModule.Declared, action, id, command, guard, ct))
                .RequirePermission(RealEstatePermissions.WorkflowCommand).ExcludeFromDescription();

        app.MapPost("/{id}/approvers", (string id, WorkflowApproversRequest asked, WorkflowApproversGuard guard, ReviewWorkflowService service, CancellationToken ct) =>
                service.ApproversAsync(RealEstateModule.Declared, id, asked, guard, ct))
            .RequirePermission(RealEstatePermissions.WorkflowCommand).ExcludeFromDescription();

        foreach (var happening in ReviewWorkflow.Happenings)
            app.MapPost($"/{{id}}/{happening}", (string id, WorkflowEventConfirmRequest asked, WorkflowEventGuard guard, ReviewWorkflowService service, CancellationToken ct) =>
                    service.ConfirmAsync(RealEstateModule.Declared, happening, id, asked, guard, ct))
                .RequirePermission(RealEstatePermissions.WorkflowCommand).ExcludeFromDescription();

        // The run record check: may this caller see the run of this listing? Only the stored run; one "no" for every reason.
        root.MapGet("/" + IRunRecordAccess.Route,
                async (string type, string id, string runId, ReviewWorkflowService service, IAccessScopes access, CancellationToken ct) =>
                    await service.MaySeeRunAsync(type, id, runId, access, ct) ? Results.NoContent() : Results.NotFound())
            .RequireAuthorization().ExcludeFromDescription();
    }
}
