using System.Net.Http.Json;
using soft.square.net.WebApi.Contracts;
using soft.square.net.WebApi.Contracts.Workflows;
using soft.square.net.WebApi.Modules.RealEstate.UseCases;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Review;
using soft.square.net.WebApi.Modules.RealEstate.Web;
using soft.square.net.WebApi.Workflows.Testing;

namespace soft.square.net.WebApi.Modules.RealEstate.WorkflowTests;

/// <summary>The platform's contract test kit, over the module's real routes: once per action and per event.</summary>
public sealed class ContractTests : IAsyncLifetime
{
    private ReviewHost _host = null!;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _host = await ReviewHost.StartAsync();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    [Theory]
    [InlineData(ReviewWorkflow.Publish)]
    [InlineData(ReviewWorkflow.Schedule)]
    [InlineData(ReviewWorkflow.Return)]
    [InlineData(ReviewWorkflow.Reject)]
    public Task AnActionMeetsTheCommandContract(string action) =>
        WorkflowCommandContract.VerifyAsync(new DecideHarness(_host, action), Ct);

    [Fact]
    public Task TheApproversRouteMeetsItsContract() => WorkflowApproversContract.VerifyAsync(new ApproversHarness(_host), Ct);

    [Theory]
    [InlineData(ReviewWorkflow.Submitted)]
    [InlineData(ReviewWorkflow.Resubmitted)]
    [InlineData(ReviewWorkflow.Withdrawn)]
    public Task AnEventMeetsTheEventContract(string happening) =>
        WorkflowEventContract.VerifyAsync(new EventHarness(_host, happening), Ct);

    private static async Task<string> SnapshotOf(ReviewHost host, string record)
    {
        var listing = await host.ReadAsync(int.Parse(record.Split(':')[2]));
        return $"{listing.Status}/{listing.Version}/{listing.ReviewRunId}/{listing.ReviewedBy}/{listing.ReviewNote}";
    }

    private sealed class ApproversHarness(ReviewHost host) : IWorkflowApproversHarness
    {
        public ModuleManifest Manifest => RealEstateModule.Declared;
        public string ActionKey => ReviewWorkflow.Publish;
        public int ActionVersion => 1;
        public string EngineId => ReviewHost.Engine;

        public async Task<WorkflowApproversContractCase> ArrangeAsync(CancellationToken ct)
        {
            host.Reset();
            var (listing, run) = await host.StartedAsync();
            var (other, _) = await host.StartedAsync();
            return new(ReviewHost.Record(listing), run, ReviewHost.AreaOf(listing), ReviewHost.Record(other), "finance", [ReviewHost.Agent]);
        }

        public async Task<WorkflowApproversReply> SendAsync(string callerId, WorkflowApproversRequest request, CancellationToken ct)
        {
            var answer = await host.ApproversAsync(request, callerId);
            return new((int)answer.StatusCode, answer.IsSuccessStatusCode ? await answer.Content.ReadFromJsonAsync<WorkflowApproversResponse>(ct) : null);
        }

        public Task<string> SnapshotAsync(string record, CancellationToken ct) => SnapshotOf(host, record);

        public Task RevokeEngineAsync(WorkflowApproversContractCase @case, CancellationToken ct)
        {
            host.Grants.Remove(ReviewHost.Tenant, ReviewHost.Engine, RealEstatePermissions.WorkflowCommand);
            return Task.CompletedTask;
        }
    }

    private sealed class DecideHarness(ReviewHost host, string action) : IWorkflowCommandHarness
    {
        public ModuleManifest Manifest => RealEstateModule.Declared;
        public string ActionKey => action;
        public int ActionVersion => 1;
        public string EngineId => ReviewHost.Engine;

        public async Task<WorkflowContractCase> ArrangeAsync(CancellationToken ct)
        {
            host.Reset();
            var (listing, run) = await host.StartedAsync();
            var (other, _) = await host.StartedAsync();
            // The reasons are required by return and reject, allowed by the others.
            return new(ReviewHost.Decision(listing, run, text: "ok", action: action), ReviewHost.Record(other), "finance", "olga");
        }

        public async Task<WorkflowContractReply> SendAsync(string callerId, WorkflowCommandEnvelope command, CancellationToken ct)
        {
            var answer = await host.CommandAsync(command, action, callerId);
            return new((int)answer.StatusCode, answer.IsSuccessStatusCode ? await answer.Content.ReadFromJsonAsync<WorkflowCommandResponse>(ct) : null);
        }

        public Task<string> SnapshotAsync(string record, CancellationToken ct) => SnapshotOf(host, record);

        public Task RevokeDeciderAsync(WorkflowContractCase @case, CancellationToken ct)
        {
            host.Grants.Remove(ReviewHost.Tenant, ReviewHost.Reviewer, RealEstatePermissions.Review);
            return Task.CompletedTask;
        }

        public Task RevokeEngineAsync(WorkflowContractCase @case, CancellationToken ct)
        {
            host.Grants.Remove(ReviewHost.Tenant, ReviewHost.Engine, RealEstatePermissions.WorkflowCommand);
            return Task.CompletedTask;
        }
    }

    private sealed class EventHarness(ReviewHost host, string happening) : IWorkflowEventHarness
    {
        public ModuleManifest Manifest => RealEstateModule.Declared;
        public string EventKey => happening;
        public int EventVersion => 1;
        public string EngineId => ReviewHost.Engine;

        public async Task<WorkflowEventContractCase> ArrangeAsync(CancellationToken ct)
        {
            host.Reset();
            if (happening == ReviewWorkflow.Submitted)
            {
                var submitted = await host.SubmittedAsync();
                var another = await host.SubmittedAsync();
                return new(await host.NoticeAsync(submitted.Id, happening), null, ReviewHost.Record(another), "finance");
            }

            var (listing, run) = await host.StartedAsync();
            var (other, _) = await host.StartedAsync();
            await host.ChangeAsync(listing, happening == ReviewWorkflow.Withdrawn ? l => l.WithdrawFromReview(DateTimeOffset.UtcNow) : l => l.Edit(
                new(l.Title + " (معدل)", l.Purpose, l.PropertyType, l.PropertySubType, l.ListPrice, l.Currency, Country: l.Country, City: l.City), ReviewHost.Agent, DateTimeOffset.UtcNow), happening);
            return new(await host.NoticeAsync(listing.Id, happening), run, ReviewHost.Record(other), "finance");
        }

        public async Task<WorkflowEventReply> SendAsync(string callerId, WorkflowEventConfirmRequest request, CancellationToken ct)
        {
            // The route's id is the record's, also when the request names something the module does not have.
            var id = request.Record.Split(':')[2];
            var answer = await host.SendAsync(HttpMethod.Post, $"workflow/listings/{id}/{happening}", callerId, request);
            return new((int)answer.StatusCode, answer.IsSuccessStatusCode ? await answer.Content.ReadFromJsonAsync<WorkflowEventConfirmation>(ct) : null);
        }

        public Task<string> SnapshotAsync(string record, CancellationToken ct) => SnapshotOf(host, record);

        public Task RevokeEngineAsync(WorkflowEventContractCase @case, CancellationToken ct)
        {
            host.Grants.Remove(ReviewHost.Tenant, ReviewHost.Engine, RealEstatePermissions.WorkflowCommand);
            return Task.CompletedTask;
        }
    }
}
