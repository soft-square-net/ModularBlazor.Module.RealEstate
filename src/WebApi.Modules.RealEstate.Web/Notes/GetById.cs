using soft.square.net.WebApi.Modules.RealEstate.UseCases.Notes;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Notes.GetById;

namespace soft.square.net.WebApi.Modules.RealEstate.Web.Notes;

/// <summary>GET /notes/{id}: one note.</summary>
public sealed class GetById : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder notes) =>
        notes.MapGet("/{id:int}", HandleAsync)
            .RequirePermission(RealEstatePermissions.Read)
            .WithName("RealEstate_GetNote");

    private static async Task<Results<Ok<NoteDto>, ProblemHttpResult>> HandleAsync(int id, ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetNoteByIdQuery(id), ct)).ToOkResult();
}
