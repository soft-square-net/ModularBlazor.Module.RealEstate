using soft.square.net.WebApi.Modules.RealEstate.UseCases.Agents;

namespace soft.square.net.WebApi.Modules.RealEstate.Web.Agents;

/// <summary>GET /agent-profile: the caller's own public entry (name and agency), 404 when they have not agreed to be listed.</summary>
public sealed class GetMine : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder agents) =>
        agents.MapGet("/", HandleAsync)
            .RequirePermission(RealEstatePermissions.Write)
            .WithName("RealEstate_GetMyAgentProfile")
            .WithSummary("Your own public entry in the property feed (Member), if you agreed to be listed.");

    private static async Task<Results<Ok<AgentProfileDto>, ProblemHttpResult>> HandleAsync(ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetMyAgentProfileQuery(), ct)).ToOkResult();
}

/// <summary>The consent text an agent accepts, in a language.</summary>
public sealed record AgentConsentDto(string Language, string Text);

/// <summary>GET /agent-profile/consent: the text shown beside the agree box.</summary>
public sealed class Consent : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder agents) =>
        agents.MapGet("/consent", (string? language) =>
                TypedResults.Ok(new AgentConsentDto(string.Equals(language, "ar", StringComparison.OrdinalIgnoreCase) ? "ar" : "en", AgentConsent.For(language))))
            .RequirePermission(RealEstatePermissions.Write)
            .WithName("RealEstate_GetAgentConsent");
}

/// <summary>The request body of agreeing: the agency to show (a unit the caller belongs to; none shows only the name), and the ticked box.</summary>
public sealed record AgentProfileRequest(Guid? OfficeUnitId, bool Consent, string? Language);

/// <summary>PUT /agent-profile: agree to show your name (from your account) and, when given, your agency in the public feed; again to change it.</summary>
public sealed class Publish : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder agents) =>
        agents.MapPut("/", HandleAsync)
            .RequirePermission(RealEstatePermissions.Write)
            .WithName("RealEstate_PublishAgentProfile")
            .WithSummary("Agree to be listed (name and agency only). Phone and email are never shown.");

    private static async Task<Results<Ok<AgentProfileDto>, ProblemHttpResult>> HandleAsync(AgentProfileRequest body, ISender sender, CancellationToken ct) =>
        (await sender.Send(new PublishAgentProfileCommand(body.OfficeUnitId, body.Consent, body.Language), ct)).ToOkResult();
}

/// <summary>DELETE /agent-profile: withdraw; the entry is deleted and the feed stops showing it. 204.</summary>
public sealed class Withdraw : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder agents) =>
        agents.MapDelete("/", HandleAsync)
            .RequirePermission(RealEstatePermissions.Write)
            .WithName("RealEstate_WithdrawAgentProfile");

    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(ISender sender, CancellationToken ct) =>
        (await sender.Send(new WithdrawAgentProfileCommand(), ct)).ToNoContentResult();
}
