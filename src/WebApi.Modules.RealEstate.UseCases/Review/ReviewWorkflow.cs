using System.Text.Json;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.Workflows;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Review;

/// <summary>
/// What this module offers the workflows of the domain <c>realestate</c>: the events it announces and the actions it carries out for the
/// review of a listing. Elsa decides the process; the listing keeps its state and the module has the last word on it.
/// </summary>
public static class ReviewWorkflow
{
    public const string Domain = "realestate";
    public const string RecordType = "listing";

    public const string Submitted = "submitted";
    public const string Resubmitted = "resubmitted";
    public const string Withdrawn = "withdrawn";

    public const string Publish = "publish";
    public const string Schedule = "schedule";
    public const string Return = "return";
    public const string Reject = "reject";

    /// <summary>The workflow a new submission starts: the id in <c>Workflows/listing-review.v1.json</c> (a module's default workflow ids start with its id).</summary>
    public const string Definition = "realestate-listing-review";

    public static readonly string[] Happenings = [Submitted, Resubmitted, Withdrawn];
    public static readonly string[] Decisions = [Publish, Schedule, Return, Reject];

    /// <summary>The area of a listing: its agency (the root of its unit path), or <c>default</c> without a unit.</summary>
    public static string Area(Listing listing)
    {
        var root = listing.UnitPath?.Split('/', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        return string.IsNullOrEmpty(root) ? "default" : root;
    }

    /// <summary>The status each decision moves a listing in review to (also the outcome it declares, by key).</summary>
    public static ListingStatus Target(string action) => action switch
    {
        Publish => ListingStatus.Active,
        Schedule => ListingStatus.ComingSoon,
        Return => ListingStatus.Draft,
        Reject => ListingStatus.Canceled,
        _ => throw new ArgumentOutOfRangeException(nameof(action), action, "Not a review decision.")
    };

    public static string Outcome(string action) => action switch
    {
        Publish => "published",
        Schedule => "scheduled",
        Return => "returned",
        Reject => "rejected",
        _ => throw new ArgumentOutOfRangeException(nameof(action), action, "Not a review decision.")
    };

    public static string Path(string segment) => $"workflow/listings/{{id}}/{segment}";

    /// <summary>The default workflow the module ships (never edit a released version: add v2).</summary>
    public const string DefaultFile = "Workflows/listing-review.v1.json";

    public static ModuleWorkflows Declaration { get; } = Build();

    private static ModuleWorkflows Build()
    {
        var versionPayload = Schema("""{ "type": "object", "required": ["version"], "properties": { "version": { "type": "integer" } } }""");
        return new(new WorkflowDomain(Domain, Titles("Real estate", "العقارات")), RealEstatePermissions.WorkflowCommand)
        {
            RecordTypes = [new WorkflowRecordType(RecordType, Titles("Listing", "إعلان عقاري"))],
            Actions =
            [
                Decision(Publish, Titles("Approve and publish the listing", "اعتماد الإعلان ونشره"), Titles("Published", "منشور"), reason: false) with
                {
                    // "Ask user" in a workflow names this action ("Approvers of this record"): who may decide is the listing's unit, then its parents.
                    ApproversPath = Path("approvers")
                },
                Decision(Schedule, Titles("Approve the listing as Coming Soon", "اعتماد الإعلان كقريبًا"), Titles("Scheduled", "مجدول"), reason: false),
                Decision(Return, Titles("Return the listing to its agent", "إعادة الإعلان إلى الوكيل"), Titles("Returned", "معاد"), reason: true),
                Decision(Reject, Titles("Reject the listing", "رفض الإعلان"), Titles("Rejected", "مرفوض"), reason: true)
            ],
            Events =
            [
                new WorkflowEventDefinition(Submitted, 1, RecordType, WorkflowEventKinds.Start, Path(Submitted), Titles("Listing submitted for review", "قُدّم إعلان للمراجعة"))
                    { PayloadSchema = versionPayload },
                new WorkflowEventDefinition(Resubmitted, 1, RecordType, WorkflowEventKinds.Signal, Path(Resubmitted), Titles("Listing edited during review", "عُدّل إعلان أثناء المراجعة"))
                    { PayloadSchema = versionPayload },
                new WorkflowEventDefinition(Withdrawn, 1, RecordType, WorkflowEventKinds.Signal, Path(Withdrawn), Titles("Listing withdrawn from review", "سُحب إعلان من المراجعة"))
                    { PayloadSchema = versionPayload }
            ],
            DefaultWorkflows = [DefaultFile]
        };
    }

    private static WorkflowActionDefinition Decision(string key, Dictionary<string, string> titles, Dictionary<string, string> outcomeTitles, bool reason) =>
        new(key, 1, RecordType, Path(key), titles, [new WorkflowOutcome(Outcome(key), outcomeTitles)])
        {
            DecisionPermission = RealEstatePermissions.Review,
            DecisionRequired = true,
            InputSchema = Schema(reason
                ? """{ "type": "object", "required": ["reason"], "properties": { "reason": { "type": "string", "minLength": 1, "maxLength": 500, "x-titles": { "en": "Reason", "ar": "السبب" } } } }"""
                : """{ "type": "object", "properties": { "note": { "type": "string", "maxLength": 500, "x-titles": { "en": "Note", "ar": "ملاحظة" } } } }""")
        };

    private static Dictionary<string, string> Titles(string en, string ar) => new() { ["en"] = en, ["ar"] = ar };

    // Cloned: the host copies the declaration after the document that read it is gone.
    private static JsonElement Schema(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}

/// <summary>Tells the workflows of the domain about a happening to a listing: saves the occurrence and the notice with the caller's change, in one transaction.</summary>
public interface IReviewAnnouncer
{
    void Announce(Listing listing, string happening);
}

/// <summary>The agent submits a draft for review. With no workflow set up for the domain the listing just stays in review, decided by hand as before.</summary>
public sealed record SubmitListingForReviewCommand(int Id, int Version) : ICommand<Result<ListingDetailDto>>;

public sealed class SubmitListingForReviewHandler(IRepository<Listing> listings, IAccessScopes access, IReviewAnnouncer announcer, IIntegrationEvents events, TimeProvider clock)
    : ICommandHandler<SubmitListingForReviewCommand, Result<ListingDetailDto>>
{
    public async ValueTask<Result<ListingDetailDto>> Handle(SubmitListingForReviewCommand command, CancellationToken ct)
    {
        var listing = await listings.FirstOrDefaultAsync(new ListingByIdSpec(command.Id), ct);
        if (listing is null) return Result<ListingDetailDto>.NotFound(ListingResults.NotFoundMessage(command.Id));
        if (!await ListingAccess.MayAsync(access, RealEstatePermissions.Write, listing, ct))
            return Result<ListingDetailDto>.Forbidden(ListingAccess.Refusal(RealEstatePermissions.Write));
        if (listing.Version != command.Version)
            return Result<ListingDetailDto>.Conflict(ListingResults.StaleMessage(command.Id, listing.Version, command.Version));

        var from = listing.Status;
        listing.SubmitForReview(clock.GetUtcNow());
        events.Publish(RealEstateEvents.ListingStatusChanged, new ListingStatusChanged(listing.Id, listing.Version, from.ToString(), listing.Status.ToString()),
            RealEstateEvents.ListingSubject(listing.Id));
        announcer.Announce(listing, ReviewWorkflow.Submitted);
        await listings.UpdateAsync(listing, ct);
        return ListingDetailDto.From(listing);
    }
}

/// <summary>The agent takes a listing back from review, to Draft. A confirmed run is told, so its task goes away.</summary>
public sealed record WithdrawListingFromReviewCommand(int Id, int Version) : ICommand<Result<ListingDetailDto>>;

public sealed class WithdrawListingFromReviewHandler(IRepository<Listing> listings, IAccessScopes access, IReviewAnnouncer announcer, IIntegrationEvents events, TimeProvider clock)
    : ICommandHandler<WithdrawListingFromReviewCommand, Result<ListingDetailDto>>
{
    public async ValueTask<Result<ListingDetailDto>> Handle(WithdrawListingFromReviewCommand command, CancellationToken ct)
    {
        var listing = await listings.FirstOrDefaultAsync(new ListingByIdSpec(command.Id), ct);
        if (listing is null) return Result<ListingDetailDto>.NotFound(ListingResults.NotFoundMessage(command.Id));
        if (!await ListingAccess.MayAsync(access, RealEstatePermissions.Write, listing, ct))
            return Result<ListingDetailDto>.Forbidden(ListingAccess.Refusal(RealEstatePermissions.Write));
        if (listing.Version != command.Version)
            return Result<ListingDetailDto>.Conflict(ListingResults.StaleMessage(command.Id, listing.Version, command.Version));

        var hadRun = listing.ReviewRunId is not null;
        listing.WithdrawFromReview(clock.GetUtcNow());
        events.Publish(RealEstateEvents.ListingStatusChanged, new ListingStatusChanged(listing.Id, listing.Version, ListingStatus.InReview.ToString(), listing.Status.ToString()),
            RealEstateEvents.ListingSubject(listing.Id));
        if (hadRun) announcer.Announce(listing, ReviewWorkflow.Withdrawn);
        await listings.UpdateAsync(listing, ct);
        return ListingDetailDto.From(listing);
    }
}
