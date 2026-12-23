using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Contracts.Workflows;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.UseCases;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Review;

namespace soft.square.net.WebApi.Modules.RealEstate.WorkflowTests;

/// <summary>What the module decides itself, beyond the platform's contract: who decides, what each decision does, the run id's life.</summary>
public sealed class ReviewRuleTests : IAsyncLifetime
{
    private ReviewHost _host = null!;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _host = await ReviewHost.StartAsync();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    [Theory]
    [InlineData(ReviewWorkflow.Publish, ListingStatus.Active, "published")]
    [InlineData(ReviewWorkflow.Schedule, ListingStatus.ComingSoon, "scheduled")]
    [InlineData(ReviewWorkflow.Return, ListingStatus.Draft, "returned")]
    [InlineData(ReviewWorkflow.Reject, ListingStatus.Canceled, "rejected")]
    public async Task EachDecisionMovesTheListingAndRecordsWhoAndWhy(string action, ListingStatus status, string outcome)
    {
        var (listing, run) = await _host.StartedAsync();

        var answer = await _host.CommandAsync(ReviewHost.Decision(listing, run, text: "ملاحظة", action: action), action);

        answer.IsSuccessStatusCode.ShouldBeTrue(await answer.Content.ReadAsStringAsync(Ct));
        (await answer.Content.ReadFromJsonAsync<WorkflowCommandResponse>(Ct))!.Outcome.ShouldBe(outcome);
        var after = await _host.ReadAsync(listing.Id);
        after.Status.ShouldBe(status);
        after.ReviewedBy.ShouldBe(ReviewHost.Reviewer);
        after.ReviewNote.ShouldBe("ملاحظة");
        after.ReviewedAt.ShouldNotBeNull();
    }

    [Fact]
    public async Task NobodyDecidesTheirOwnListing()
    {
        var (listing, run) = await _host.StartedAsync();
        _host.Grants.Add(ReviewHost.Tenant, ReviewHost.Agent, RealEstatePermissions.Review, ReviewHost.Scope(ReviewHost.Agency));

        var answer = await _host.CommandAsync(ReviewHost.Decision(listing, run, person: ReviewHost.Agent), ReviewWorkflow.Publish);

        ((int)answer.StatusCode).ShouldBe(403);
        (await _host.ReadAsync(listing.Id)).Status.ShouldBe(ListingStatus.InReview);
    }

    [Fact]
    public async Task ADecisionOnAnEditedListingIsRefusedBecauseItsVersionMoved()
    {
        var (listing, run) = await _host.StartedAsync();
        var stale = ReviewHost.Decision(listing, run);
        await _host.ChangeAsync(listing, l => l.Edit(new(l.Title + "!", l.Purpose, l.PropertyType, l.PropertySubType, l.ListPrice, l.Currency, Country: l.Country, City: l.City), ReviewHost.Agent, DateTimeOffset.UtcNow), ReviewWorkflow.Resubmitted);

        var answer = await _host.CommandAsync(stale, ReviewWorkflow.Publish);

        ((int)answer.StatusCode).ShouldBe(409);
        (await _host.ReadAsync(listing.Id)).Status.ShouldBe(ListingStatus.InReview);
    }

    [Fact]
    public async Task ADecisionOnAWithdrawnListingIsRefused()
    {
        var (listing, run) = await _host.StartedAsync();
        var after = await _host.ChangeAsync(listing, l => l.WithdrawFromReview(DateTimeOffset.UtcNow), ReviewWorkflow.Withdrawn);

        var answer = await _host.CommandAsync(ReviewHost.Decision(after, run), ReviewWorkflow.Publish);

        ((int)answer.StatusCode).ShouldBe(409);
        (await _host.ReadAsync(listing.Id)).Status.ShouldBe(ListingStatus.Draft);
    }

    [Fact]
    public async Task TheSameCommandSentAgainGetsTheSameAnswerAndChangesNothingMore()
    {
        var (listing, run) = await _host.StartedAsync();
        var command = ReviewHost.Decision(listing, run);

        var first = await _host.CommandAsync(command, ReviewWorkflow.Publish);
        var second = await _host.CommandAsync(command, ReviewWorkflow.Publish);

        first.IsSuccessStatusCode.ShouldBeTrue();
        second.IsSuccessStatusCode.ShouldBeTrue();
        (await second.Content.ReadFromJsonAsync<WorkflowCommandResponse>(Ct))!.Replayed.ShouldBeTrue();
        (await _host.ReadAsync(listing.Id)).Version.ShouldBe(listing.Version + 1);
    }

    [Fact]
    public async Task TheApproversAreTheUnitsOfTheListingNearestFirstAndNeverItsAgent()
    {
        var (listing, run) = await _host.StartedAsync();

        var answer = await _host.ApproversAsync(new(run, ReviewHost.Record(listing), ReviewHost.AreaOf(listing)) { });
        var approvers = (await answer.Content.ReadFromJsonAsync<WorkflowApproversResponse>(Ct))!;

        approvers.Levels.Count.ShouldBe(2);
        approvers.Levels[0].ShouldBe([ReviewHost.Scope(ReviewHost.Branch)]);
        approvers.Levels[1].ShouldBe([ReviewHost.Scope(ReviewHost.Agency)]);
        approvers.Excluded.ShouldBe([ReviewHost.Agent]);
    }

    [Fact]
    public async Task ASubmissionStartsOneRunAndAnotherRunCannotTakeItsPlace()
    {
        var listing = await _host.SubmittedAsync();
        var notice = await _host.NoticeAsync(listing.Id, ReviewWorkflow.Submitted);
        var first = ReviewHost.NewRunId();

        var one = await _host.ConfirmAsync(notice, first);
        var two = await _host.ConfirmAsync(notice, ReviewHost.NewRunId());

        one.IsSuccessStatusCode.ShouldBeTrue();
        (await two.Content.ReadFromJsonAsync<WorkflowEventConfirmation>(Ct))!.RunId.ShouldBe(first);
        (await _host.ReadAsync(listing.Id)).ReviewRunId.ShouldBe(first);
    }

    [Fact]
    public async Task ASubmissionOfAListingThatLeftReviewStartsNothing()
    {
        var listing = await _host.SubmittedAsync();
        var notice = await _host.NoticeAsync(listing.Id, ReviewWorkflow.Submitted);
        await _host.ChangeAsync(listing, l => l.WithdrawFromReview(DateTimeOffset.UtcNow), ReviewWorkflow.Withdrawn);

        var answer = await _host.ConfirmAsync(notice, ReviewHost.NewRunId());

        answer.IsSuccessStatusCode.ShouldBeFalse();
        (await _host.ReadAsync(listing.Id)).ReviewRunId.ShouldBeNull();
    }

    [Fact]
    public async Task ASubmissionOfAListingWithoutAUnitIsRefusedByTheListing()
    {
        var draft = await _host.InDatabaseAsync(async db =>
        {
            var created = Listing.Create(ReviewHost.Agent, new("بدون وحدة", ListingPurpose.ForSale, "Residential", null, 1m, "EGP", Country: "EG", City: "x"), DateTimeOffset.UtcNow);
            db.Listings.Add(created);
            await db.SaveChangesAsync();
            return created;
        });

        Should.Throw<soft.square.net.WebApi.SharedKernel.DomainException>(() => draft.SubmitForReview(DateTimeOffset.UtcNow));
    }

    [Fact]
    public async Task WhileAReviewRunIsLiveOnlyTheReviewMovesTheListing()
    {
        var (listing, _) = await _host.StartedAsync();
        var live = await _host.ReadAsync(listing.Id);

        live.ReviewLive.ShouldBeTrue();
        Should.Throw<soft.square.net.WebApi.SharedKernel.DomainException>(() => live.ChangeStatus(ListingStatus.Active, null, DateTimeOffset.UtcNow));
    }

    [Fact]
    public void TheDeclarationHasTheDomainTheEventsAndTheActions()
    {
        var workflows = ReviewWorkflow.Declaration;

        workflows.Domain.Key.ShouldBe("realestate");
        workflows.CommandPermission.ShouldBe(RealEstatePermissions.WorkflowCommand);
        workflows.Events!.Select(e => e.Key).ShouldBe(["submitted", "resubmitted", "withdrawn"]);
        workflows.Actions!.Select(a => a.Key).ShouldBe(["publish", "schedule", "return", "reject"]);
        workflows.Actions!.ShouldAllBe(a => a.DecisionPermission == RealEstatePermissions.Review && a.DecisionRequired);
    }

    [Fact]
    public async Task AnEditWhileARunWaitsStartsANewReviewOnceAndTheNewRunReplacesTheOldOne()
    {
        var (listing, oldRun) = await _host.StartedAsync();
        await _host.ChangeAsync(listing, l => l.Edit(new(l.Title + "!", l.Purpose, l.PropertyType, l.PropertySubType, l.ListPrice, l.Currency, Country: l.Country, City: l.City), ReviewHost.Agent, DateTimeOffset.UtcNow), ReviewWorkflow.Resubmitted);
        var notice = await _host.NoticeAsync(listing.Id, ReviewWorkflow.Resubmitted);

        (await _host.ConfirmAsync(notice, oldRun)).IsSuccessStatusCode.ShouldBeTrue();
        (await _host.ConfirmAsync(notice, oldRun)).IsSuccessStatusCode.ShouldBeTrue(); // asked again: nothing more is started
        var started = await _host.InDatabaseAsync(db => db.ReviewOccurrences.Where(o => o.ListingId == listing.Id && o.Event == ReviewWorkflow.Submitted).CountAsync());
        started.ShouldBe(2); // the first submission and the restart
        (await _host.ReadAsync(listing.Id)).ReviewRunId.ShouldBe(oldRun);

        var restart = await _host.NoticeAsync(listing.Id, ReviewWorkflow.Submitted);
        var newRun = ReviewHost.NewRunId();
        (await _host.ConfirmAsync(restart, newRun)).IsSuccessStatusCode.ShouldBeTrue();
        var after = await _host.ReadAsync(listing.Id);
        after.ReviewRunId.ShouldBe(newRun);
        (await _host.CommandAsync(ReviewHost.Decision(after, oldRun), ReviewWorkflow.Publish)).IsSuccessStatusCode.ShouldBeFalse();
        (await _host.CommandAsync(ReviewHost.Decision(after, newRun), ReviewWorkflow.Publish)).IsSuccessStatusCode.ShouldBeTrue();
    }
}
