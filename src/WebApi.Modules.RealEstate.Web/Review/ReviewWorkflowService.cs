using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Contracts;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.Runs;
using soft.square.net.WebApi.Contracts.Workflows;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.SharedKernel;
using soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Review;

namespace soft.square.net.WebApi.Modules.RealEstate.Web.Review;

/// <summary>Tells the workflows about a happening to a listing: the occurrence and the notice (in the outbox) are saved with the caller's change.</summary>
public sealed class ReviewAnnouncer(RealEstateDbContext db, IIntegrationEvents events, TimeProvider clock) : IReviewAnnouncer
{
    public void Announce(Listing listing, string happening)
    {
        var occurrence = new ReviewOccurrence
        {
            Id = Guid.NewGuid().ToString("n"), ListingId = listing.Id, Event = happening, CreatedAt = clock.GetUtcNow()
        };
        db.ReviewOccurrences.Add(occurrence);
        var record = new RunRecordRef(RealEstateModule.Id, ReviewWorkflow.RecordType, listing.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToString();
        // Only a notice: which event, of which record, in which area. The engine asks the confirm route for the rest.
        events.Publish(WorkflowSignal.TypeOf(RealEstateModule.Id), new WorkflowSignal(happening, 1, record, ReviewWorkflow.Area(listing), occurrence.Id), record);
    }
}

/// <summary>What the platform's guards read of a listing, in the current tenant.</summary>
public sealed class ListingWorkflowRecords(RealEstateDbContext db) : IWorkflowCommandRecords
{
    public async Task<WorkflowRecordState?> FindRecordAsync(RunRecordRef record, CancellationToken ct) =>
        int.TryParse(record.Id, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id)
        && await db.Listings.AsNoTracking().SingleOrDefaultAsync(l => l.Id == id, ct) is { } listing
            ? new WorkflowRecordState(listing.ReviewRunId, ReviewWorkflow.Area(listing), listing.Scopes)
            : null;

    public async Task<AppliedWorkflowCommand?> FindAppliedAsync(string commandId, CancellationToken ct) =>
        await db.AppliedReviewCommands.AsNoTracking().SingleOrDefaultAsync(c => c.CommandId == commandId, ct) is { } applied
            ? new AppliedWorkflowCommand(applied.RequestHash, JsonSerializer.Deserialize<WorkflowCommandResponse>(applied.Response, JsonSerializerOptions.Web)!)
            : null;
}

/// <summary>
/// The module's side of the workflow contract for the review of a listing. The platform's guards make the shared checks first (who
/// calls, the command id, the record's run and area, the person who decided); what is left here is the module's own data. Written
/// against the guards' contract tests; not run against the engine yet (R2).
/// </summary>
public sealed class ReviewWorkflowService(RealEstateDbContext db, ListingWorkflowRecords records, IIntegrationEvents events, IReviewAnnouncer announcer, TimeProvider clock)
{
    /// <summary>The four decisions: approve (publish or schedule), return, reject.</summary>
    public async Task<Microsoft.AspNetCore.Http.IResult> DecideAsync(ModuleManifest manifest, string action, string id, WorkflowCommandEnvelope? command, WorkflowCommandGuard guard, CancellationToken ct)
    {
        var check = await guard.CheckAsync(manifest, new(action, 1, id, command), records, ct);
        if (check.Refusal is { } refusal) return refusal.ToResult();
        if (check.Replay is { } replay) return Results.Ok(replay);
        var accepted = check.Accepted!;
        var envelope = accepted.Command;

        var listingId = int.Parse(accepted.Record.Id, System.Globalization.CultureInfo.InvariantCulture);
        var listing = await db.Listings.SingleAsync(l => l.Id == listingId, ct);
        // The guard checked the person's permission. That nobody decides their own listing is this module's rule.
        var decider = envelope.Decision!.UserId;
        if (string.Equals(decider, listing.ListAgentKey, StringComparison.OrdinalIgnoreCase))
            return new WorkflowRefusal(StatusCodes.Status403Forbidden, WorkflowRefusal.Decision, "Nobody decides the review of their own listing.").ToResult();
        if (listing.Version != envelope.ExpectedVersion || !listing.ReviewLive)
            return Results.Problem($"The listing is {listing.Status}, version {listing.Version}.", statusCode: StatusCodes.Status409Conflict);

        var from = listing.Status;
        try { listing.Decide(ReviewWorkflow.Target(action), decider, Note(envelope.Input), clock.GetUtcNow()); }
        catch (DomainException problem) { return Results.Problem(problem.Message, statusCode: StatusCodes.Status409Conflict); }
        events.Publish(RealEstateEvents.ListingStatusChanged, new ListingStatusChanged(listing.Id, listing.Version, from.ToString(), listing.Status.ToString()),
            RealEstateEvents.ListingSubject(listing.Id));

        var response = new WorkflowCommandResponse(ReviewWorkflow.Outcome(action), listing.Version);
        db.AppliedReviewCommands.Add(new AppliedReviewCommand
        {
            CommandId = envelope.CommandId, RequestHash = accepted.RequestHash,
            Response = JsonSerializer.Serialize(response, JsonSerializerOptions.Web), AppliedAt = clock.GetUtcNow()
        });

        // One transaction: the unique command id and the listing's version decide between two saves at once.
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            if (await records.FindAppliedAsync(envelope.CommandId, ct) is { } done && done.RequestHash == accepted.RequestHash)
                return Results.Ok(done.Response with { Replayed = true });
            return Results.Problem("The listing changed meanwhile.", statusCode: StatusCodes.Status409Conflict);
        }
        return Results.Ok(response);
    }

    /// <summary>
    /// The approvers route of <c>publish</c>: whoever holds the review permission on the listing's unit now, then on the units above it,
    /// never the listing's agent. The engine applies the rule; the answer grants nothing.
    /// </summary>
    public async Task<Microsoft.AspNetCore.Http.IResult> ApproversAsync(ModuleManifest manifest, string id, WorkflowApproversRequest? asked, WorkflowApproversGuard guard, CancellationToken ct)
    {
        var check = await guard.CheckAsync(manifest, new(ReviewWorkflow.Publish, 1, id, asked), records, ct);
        if (check.Refusal is { } refusal) return refusal.ToResult();
        var accepted = check.Accepted!;

        var listingId = int.Parse(accepted.Record.Id, System.Globalization.CultureInfo.InvariantCulture);
        var listing = await db.Listings.AsNoTracking().SingleAsync(l => l.Id == listingId, ct);
        // Scopes are root first; the rule wants the nearest unit first, one level each.
        IReadOnlyList<IReadOnlyList<string>> levels = [.. listing.Scopes.Reverse().Select(scope => (IReadOnlyList<string>)[scope])];
        return Results.Ok(accepted.Answer(levels, null, [listing.ListAgentKey]));
    }

    /// <summary>The confirm route of the events <c>submitted</c> (start), <c>resubmitted</c> and <c>withdrawn</c> (signals).</summary>
    public async Task<Microsoft.AspNetCore.Http.IResult> ConfirmAsync(ModuleManifest manifest, string happening, string id, WorkflowEventConfirmRequest? asked, WorkflowEventGuard guard, CancellationToken ct)
    {
        var check = await guard.CheckAsync(manifest, new(happening, 1, id, asked), records, ct);
        if (check.Refusal is { } refusal) return refusal.ToResult();
        var accepted = check.Accepted!;
        var starts = accepted.Event.Kind == WorkflowEventKinds.Start;

        // Only what this module raised, for this listing and this event.
        var listingId = int.Parse(accepted.Record.Id, System.Globalization.CultureInfo.InvariantCulture);
        var occurrence = await db.ReviewOccurrences.SingleOrDefaultAsync(o => o.Id == accepted.Request.Occurrence, ct);
        if (occurrence is null || occurrence.ListingId != listingId || occurrence.Event != happening)
            return WorkflowRefusal.NotConfirmed.ToResult();
        var listing = await db.Listings.SingleAsync(l => l.Id == listingId, ct);

        if (starts && occurrence.RunId is null)
        {
            // Withdrawn, decided or edited past this submission before any workflow asked: nothing is left to start.
            if (listing.Status != ListingStatus.InReview) return WorkflowRefusal.NotConfirmed.ToResult();
            occurrence.RunId = accepted.Request.RunId;
            listing.AttachReviewRun(accepted.Request.RunId);
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException)
            {
                // Someone else's id, or a change to the listing, came first: answer what is stored, or ask to be asked again.
                db.ChangeTracker.Clear();
                occurrence = await db.ReviewOccurrences.AsNoTracking().SingleAsync(o => o.Id == accepted.Request.Occurrence, ct);
                if (occurrence.RunId is null) return Results.Problem("The listing changed meanwhile.", statusCode: StatusCodes.Status409Conflict);
                listing = await db.Listings.AsNoTracking().SingleAsync(l => l.Id == listingId, ct);
            }
        }

        // An edit while the run waited: the workflow ends this run (its question was about content that has changed). The module then
        // starts the review again, in the same save, so the reviewer is asked about what is there now. Once only: the occurrence keeps
        // the run. The old run stays stored until the new one's start is confirmed (which replaces it), so a repeated confirmation of
        // this signal still finds its run.
        if (happening == ReviewWorkflow.Resubmitted && occurrence.RunId is null)
        {
            occurrence.RunId = accepted.Request.RunId;
            if (listing.ReviewLive) announcer.Announce(listing, ReviewWorkflow.Submitted);
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException)
            {
                db.ChangeTracker.Clear();
                return Results.Problem("The listing changed meanwhile.", statusCode: StatusCodes.Status409Conflict);
            }
        }

        var payload = JsonSerializer.SerializeToElement(new { version = listing.Version });
        return Results.Ok(new WorkflowEventConfirmation(
            starts ? occurrence.RunId! : accepted.Request.RunId, accepted.Record.ToString(), ReviewWorkflow.Area(listing),
            starts ? ReviewWorkflow.Definition : null, payload));
    }

    /// <summary>The run record check: may the caller see the run of this listing? Only the stored run, and the same rule as the listing itself. One "no" for every reason.</summary>
    public async Task<bool> MaySeeRunAsync(string type, string id, string runId, IAccessScopes access, CancellationToken ct)
    {
        if (type != ReviewWorkflow.RecordType || !int.TryParse(id, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var listingId)) return false;
        var listing = await db.Listings.AsNoTracking().SingleOrDefaultAsync(l => l.Id == listingId, ct);
        return listing is { ReviewRunId: { } stored } && stored == runId
            && (await access.HasPermissionAsync(RealEstatePermissions.Read, listing.Scopes, ct)
                || await access.HasPermissionAsync(RealEstatePermissions.Review, listing.Scopes, ct)
                || (access.UserId is { Length: > 0 } me && me == listing.ListAgentKey));
    }

    private static string? Note(JsonElement? input)
    {
        if (input is not { ValueKind: JsonValueKind.Object } o) return null;
        foreach (var name in new[] { "reason", "note" })
            if (o.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String) return value.GetString();
        return null;
    }
}
