using System.Text.Json;
using soft.square.net.WebApi.Contracts.Decisions;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Review;

namespace soft.square.net.WebApi.Modules.RealEstate.WorkflowTests;

/// <summary>
/// The default workflow file against what the module declares: every step is a declared action or event, every decision names a
/// question that offers its choice, every port is an outcome, and the inputs an action needs are asked for. The engine's own checks
/// (publishing refuses what is wrong) are the same; this finds the mistake at build time. Not a run on the engine.
/// </summary>
public sealed class DefaultWorkflowTests
{
    private static readonly string Path = System.IO.Path.Combine(AppContext.BaseDirectory, ReviewWorkflow.DefaultFile);

    private static JsonElement Root() => JsonDocument.Parse(File.ReadAllText(Path)).RootElement.GetProperty("root");

    private static List<JsonElement> Steps() => [.. Root().GetProperty("activities").EnumerateArray()];

    private static string Literal(JsonElement step, string input) => step.GetProperty(input).GetProperty("expression").GetProperty("value").GetString()!;

    [Fact]
    public void TheFileIsShippedAndNamedByTheManifest()
    {
        File.Exists(Path).ShouldBeTrue();
        new FileInfo(Path).Length.ShouldBeLessThan(256 * 1024);
        ReviewWorkflow.Declaration.DefaultWorkflows.ShouldBe([ReviewWorkflow.DefaultFile]);
        var document = JsonDocument.Parse(File.ReadAllText(Path)).RootElement;
        document.GetProperty("definitionId").GetString().ShouldBe(ReviewWorkflow.Definition);
        document.GetProperty("version").GetInt32().ShouldBe(1);
    }

    [Fact]
    public void EveryProviderStepIsDeclaredByTheModule()
    {
        var workflows = ReviewWorkflow.Declaration;
        foreach (var step in Steps())
        {
            var type = step.GetProperty("type").GetString()!;
            const string actions = "SoftSquare.Providers.Actions.realestate.";
            const string signals = "SoftSquare.Providers.Signals.realestate.";
            if (type.StartsWith(actions, StringComparison.Ordinal))
            {
                var key = type[actions.Length..];
                workflows.Actions!.ShouldContain(a => a.Key == key);
            }
            else if (type.StartsWith(signals, StringComparison.Ordinal))
            {
                var key = type[signals.Length..];
                workflows.Events!.ShouldContain(e => e.Key == key && e.Kind == "signal");
            }
            else
                new[] { "Elsa.Start", "Elsa.Finish", "Platform.AskUser" }.ShouldContain(type);
        }
    }

    [Fact]
    public void EveryDecisionNamesAQuestionThatOffersItsChoiceAndAsksForItsInput()
    {
        var steps = Steps();
        foreach (var step in steps.Where(s => s.GetProperty("type").GetString()!.Contains(".Actions.")))
        {
            var key = step.GetProperty("name").GetString()!;
            var action = ReviewWorkflow.Declaration.Actions!.Single(a => a.Key == key);
            var question = steps.Single(s => s.GetProperty("name").GetString() == Literal(step, "decisionStep"));
            question.GetProperty("type").GetString().ShouldBe("Platform.AskUser");
            JsonSerializer.Deserialize<string[]>(question.GetProperty("choices").GetProperty("expression").GetProperty("value").GetString()!)!
                .ShouldContain(Literal(step, "decisionChoice"));
            Literal(step, "decisionChoice").ShouldBe(key);

            // What the action requires must be a required or optional field of the question that is carried out.
            DecisionSchema.TryRead(action.InputSchema!.Value, out var needed, out _).ShouldBeTrue();
            DecisionSchema.TryRead(JsonDocument.Parse(Literal(question, "fieldsSchema")).RootElement, out var asked, out _).ShouldBeTrue();
            foreach (var field in needed.Where(f => f.Required))
                asked.ShouldContain(f => f.Key == field.Key && f.Required, $"'{key}' needs '{field.Key}' and its question must require it");
            foreach (var field in asked)
                needed.ShouldContain(f => f.Key == field.Key, $"the question of '{key}' offers '{field.Key}', which the action does not take");
        }
    }

    [Fact]
    public void EveryConnectionLeavesThroughAPortTheStepHasAndEveryStepIsReached()
    {
        var steps = Steps();
        var connections = Root().GetProperty("connections").EnumerateArray().ToList();
        foreach (var link in connections)
        {
            var from = steps.Single(s => s.GetProperty("name").GetString() == link.GetProperty("source").GetProperty("activity").GetString());
            var port = link.GetProperty("source").GetProperty("port").GetString()!;
            var type = from.GetProperty("type").GetString()!;
            if (type == "Platform.AskUser")
                JsonSerializer.Deserialize<string[]>(from.GetProperty("choices").GetProperty("expression").GetProperty("value").GetString()!)!.ShouldContain(port);
            else if (type.Contains(".Actions."))
                ReviewWorkflow.Declaration.Actions!.Single(a => a.Key == from.GetProperty("name").GetString()).Outcomes.ShouldContain(o => o.Key == port);
            else port.ShouldBe("Done");
        }

        var reached = connections.Select(c => c.GetProperty("target").GetProperty("activity").GetString()).ToHashSet();
        foreach (var step in steps.Where(s => s.GetProperty("type").GetString() != "Elsa.Start"))
            reached.ShouldContain(step.GetProperty("name").GetString());
    }

    [Fact]
    public void ThePublishAndScheduleQuestionsGoToTheRecordsApprovers()
    {
        foreach (var step in Steps().Where(s => s.GetProperty("type").GetString() == "Platform.AskUser"))
        {
            Literal(step, "approversOf").ShouldBe(ReviewWorkflow.Publish);
            ReviewWorkflow.Declaration.Actions!.Single(a => a.Key == ReviewWorkflow.Publish).ApproversPath.ShouldNotBeNull();
            Literal(step, "titleAr").ShouldNotBeNullOrWhiteSpace();
        }
    }
}
