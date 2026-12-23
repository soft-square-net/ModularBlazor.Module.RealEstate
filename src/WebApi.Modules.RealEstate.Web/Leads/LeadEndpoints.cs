using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Leads;

namespace soft.square.net.WebApi.Modules.RealEstate.Web.Leads;

/// <summary>GET /leads: one page of the agency's enquiries, newest first.</summary>
public sealed class List : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder leads) =>
        leads.MapGet("/", HandleAsync)
            .RequirePermission(RealEstatePermissions.Leads)
            .WithName("RealEstate_ListLeads")
            .WithSummary("One page of enquiries, newest first; narrow by status, listing, assignee (assigned=me, none or a user id) or text (name, email, phone).");

    private static async Task<Results<Ok<LeadPage>, ProblemHttpResult>> HandleAsync(ISender sender, CancellationToken ct,
        int page = 1, int pageSize = 20, LeadStatus? status = null, int? listingId = null, string? text = null, string? assigned = null) =>
        (await sender.Send(new ListLeadsQuery(new LeadFilter(status, listingId, text, assigned), page, pageSize), ct)).ToOkResult();
}

/// <summary>GET /leads/mine: one page of the caller's own enquiries (assigned to them, or assigned to nobody and about their listing). No grant needed.</summary>
public sealed class Mine : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder leads) =>
        leads.MapGet("/mine", HandleAsync)
            .RequireAuthorization()
            .WithName("RealEstate_ListMyLeads")
            .WithSummary("The caller's own enquiries, newest first: assigned to them, or assigned to nobody and about a listing of theirs; narrow by status or text. Needs no grant, only a signed-in user.");

    private static async Task<Results<Ok<LeadPage>, ProblemHttpResult>> HandleAsync(ISender sender, CancellationToken ct,
        int page = 1, int pageSize = 20, LeadStatus? status = null, string? text = null) =>
        (await sender.Send(new ListMyLeadsQuery(new LeadFilter(status, Text: text), page, pageSize), ct)).ToOkResult();
}

/// <summary>GET /leads/{id}: one enquiry (also what a visitor gets when they ask to see their data).</summary>
public sealed class GetById : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder leads) =>
        leads.MapGet("/{id:int}", HandleAsync)
            .RequireAuthorization() // the use case decides: a grant for the lead's unit or tenant, or the lead is the caller's own
            .WithName("RealEstate_GetLead");

    private static async Task<Results<Ok<LeadDto>, ProblemHttpResult>> HandleAsync(int id, ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetLeadQuery(id), ct)).ToOkResult();
}

/// <summary>The request body of a follow-up.</summary>
public sealed record LeadFollowUp(int Version, LeadStatus Status, string? Note);

/// <summary>PUT /leads/{id}: set the status and the private note, at the version the caller read.</summary>
public sealed class Follow : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder leads) =>
        leads.MapPut("/{id:int}", HandleAsync)
            .RequireAuthorization() // the use case decides: a grant for the lead's unit or tenant, or the lead is the caller's own
            .WithName("RealEstate_FollowLead");

    private static async Task<Results<Ok<LeadDto>, ProblemHttpResult>> HandleAsync(int id, LeadFollowUp body, ISender sender, CancellationToken ct) =>
        (await sender.Send(new FollowLeadCommand(id, body.Version, body.Status, body.Note), ct)).ToOkResult();
}

/// <summary>The request body of an assignment: the user to hand the lead to, or null to take it back.</summary>
public sealed record LeadAssignmentBody(int Version, string? UserId);

/// <summary>POST /leads/{id}/assign: hand a lead to a user of the tenant, or take it back (userId null). Needs realestate.leads.assign.</summary>
public sealed class Assign : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder leads) =>
        leads.MapPost("/{id:int}/assign", HandleAsync)
            .RequirePermission(RealEstatePermissions.LeadsAssign)
            .WithName("RealEstate_AssignLead")
            .WithSummary("Hand a lead to a member of the tenant (or take it back with a null userId). Published as realestate.lead-assigned.v1, ids only; not for a lead passed on to a portal agency.");

    private static async Task<Results<Ok<LeadDto>, ProblemHttpResult>> HandleAsync(int id, LeadAssignmentBody body, ISender sender, CancellationToken ct) =>
        (await sender.Send(new AssignLeadCommand(id, body.Version, body.UserId), ct)).ToOkResult();
}

/// <summary>POST /leads/{id}/take?version=: take an unassigned lead for oneself.</summary>
public sealed class Take : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder leads) =>
        leads.MapPost("/{id:int}/take", HandleAsync)
            .RequireAuthorization() // the use case decides who may see the lead
            .WithName("RealEstate_TakeLead")
            .WithSummary("Take a lead nobody has yet. Someone else's lead is not taken from them (that is an assignment).");

    private static async Task<Results<Ok<LeadDto>, ProblemHttpResult>> HandleAsync(int id, int version, ISender sender, CancellationToken ct) =>
        (await sender.Send(new TakeLeadCommand(id, version), ct)).ToOkResult();
}

/// <summary>POST /leads/{id}/forward?version=: try to pass a lead that was not delivered on to its agency again.</summary>
public sealed class RetryForward : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder leads) =>
        leads.MapPost("/{id:int}/forward", HandleAsync)
            .RequirePermission(RealEstatePermissions.Leads)
            .WithName("RealEstate_RetryLeadForward")
            .WithSummary("Pass a lead that was not delivered on to its agency again (the forwarder tries within a minute).");

    private static async Task<Results<Ok<LeadDto>, ProblemHttpResult>> HandleAsync(int id, int version, ISender sender, CancellationToken ct) =>
        (await sender.Send(new RetryLeadForwardCommand(id, version), ct)).ToOkResult();
}

/// <summary>DELETE /leads/{id}?version=: erase an enquiry on the visitor's request; 204.</summary>
public sealed class Delete : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder leads) =>
        leads.MapDelete("/{id:int}", HandleAsync)
            .RequirePermission(RealEstatePermissions.Leads)
            .WithName("RealEstate_DeleteLead");

    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(int id, int version, ISender sender, CancellationToken ct) =>
        (await sender.Send(new DeleteLeadCommand(id, version), ct)).ToNoContentResult();
}

/// <summary>POST /leads/purge: the retention job. Deletes the enquiries past their retention time; run it daily (an operator or the host's scheduler).</summary>
public sealed class Purge : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder leads) =>
        leads.MapPost("/purge", HandleAsync)
            .RequirePermission(RealEstatePermissions.Leads)
            .WithName("RealEstate_PurgeLeads")
            .WithSummary("Delete the enquiries past their retention time (up to 1000 per call).");

    private static async Task<Results<Ok<PurgeResult>, ProblemHttpResult>> HandleAsync(ISender sender, CancellationToken ct) =>
        (await sender.Send(new PurgeExpiredLeadsCommand(), ct)).ToOkResult();
}

/// <summary>GET /leads/export: the enquiries (optionally one status or listing) as a CSV file; no-store.</summary>
public sealed class Export : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder leads) =>
        leads.MapGet("/export", HandleAsync)
            .RequirePermission(RealEstatePermissions.Leads)
            .Produces<string>(StatusCodes.Status200OK, "text/csv")
            .WithName("RealEstate_ExportLeads")
            .WithSummary("The enquiries as CSV (up to 5000 rows).");

    private static async Task<Results<ContentHttpResult, ProblemHttpResult>> HandleAsync(HttpContext http, ISender sender, CancellationToken ct, LeadStatus? status = null, int? listingId = null, string? assigned = null)
    {
        var result = await sender.Send(new ExportLeadsQuery(new LeadFilter(status, listingId, Assigned: assigned)), ct);
        if (!result.IsSuccess) return result.ToProblem();
        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers.ContentDisposition = "attachment; filename=\"leads.csv\"";
        return TypedResults.Text(result.Value, "text/csv; charset=utf-8");
    }
}
