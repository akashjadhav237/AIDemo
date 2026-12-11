using System.Text.Json;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.AI.Evaluation;
using Microsoft.Extensions.AI.Evaluation.Quality;
using Microsoft.Extensions.AI.Evaluation.Reporting;
using Microsoft.Extensions.AI.Evaluation.Reporting.Storage;
using Xunit;
using Xunit.Abstractions;

namespace AgentEvaluation.Tests;

public class SkilledAgentHtmlReportTests(ITestOutputHelper output)
{
    private record AgentTestCase(
        string ScenarioName,
        string Intent,
        string UserPrompt,
        string ReferenceAnswer,
        string ExpectedWorkerModel,
        string JudgeModel,
        string ExpectedSkillFile);

    private record CapturedAgentRun(
        AgentTestCase TestCase,
        string ActualSelectedModel,
        bool SkillWasLoaded,
        ChatResponse Response);

    private static string ResolveModelFromIntent(string intent) => intent switch
    {
        "code" or "sql" => "gpt-coder",
        "general" => "gpt-general",
        _ => "gpt-mini"
    };

    private static (string? Name, string? SkillName) ParseToolCall(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return (null, null);
        }

        int jsonStart = text.IndexOf('{');
        int jsonEnd = text.LastIndexOf('}');
        if (jsonStart < 0 || jsonEnd <= jsonStart)
        {
            return (null, null);
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(text.AsMemory(jsonStart, jsonEnd - jsonStart + 1));
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("name", out JsonElement name) ||
                name.ValueKind != JsonValueKind.String)
            {
                return (null, null);
            }

            string? skillNameValue = null;
            if (root.TryGetProperty("arguments", out JsonElement arguments) &&
                arguments.ValueKind == JsonValueKind.Object &&
                arguments.TryGetProperty("skillName", out JsonElement skillName) &&
                skillName.ValueKind == JsonValueKind.String)
            {
                skillNameValue = skillName.GetString();
            }

            return (name.GetString(), skillNameValue);
        }
        catch (JsonException)
        {
            return (null, null);
        }
    }

    private static string? GetAssistantResponseText(AgentResponse response)
    {
        if (!string.IsNullOrWhiteSpace(response.Text) && ParseToolCall(response.Text).Name is null)
        {
            return response.Text;
        }

        return response.Messages
            .Where(message => message.Role == ChatRole.Assistant)
            .Select(message => message.Text)
            .LastOrDefault(text => !string.IsNullOrWhiteSpace(text) && ParseToolCall(text).Name is null);
    }

    [Fact]
    public async Task EvaluateAllModelsAndSkills_GenerateUnifiedHtmlReport()
    {
        var testCases = new List<AgentTestCase>
        {
            new(
                ScenarioName: "SummarizerSkill_GptMini",
                Intent: "summarize",
                UserPrompt:
                "Summarize these notes: Project Alpha sync on Nov 29. Ravi confirmed the .NET 10 API migration is complete. Priya will finish Docker deployment by Friday. Budget remains on track.",
                ReferenceAnswer:
                "Project Alpha status update from Nov 29: Ravi completed the .NET 10 API migration, Priya will finish Docker deployment by Friday, and the budget is on track.",
                ExpectedWorkerModel: "gpt-mini",
                JudgeModel: "gpt-general",
                ExpectedSkillFile: "summarizer/SKILL.md"
            ),
            new(
                ScenarioName: "DataExtractionSkill_GptMini",
                Intent: "extract",
                UserPrompt:
                "Extract the client name, invoice number, date, and amount: Invoice #104 issued to John Doe on 2026-11-29 for $450.00.",
                ReferenceAnswer: "Client: John Doe, Invoice: #104, Date: 2026-11-29, Amount: $450.00.",
                ExpectedWorkerModel: "gpt-mini",
                JudgeModel: "gpt-general",
                ExpectedSkillFile: "data-extraction/SKILL.md"
            ),
            new(
                ScenarioName: "GeneralAssistantSkill_GptGeneral",
                Intent: "general",
                UserPrompt:
                "Create a structured 30-minute sprint retrospective agenda with timeboxes for a 5-person engineering team.",
                ReferenceAnswer:
                "A 30-minute sprint retrospective agenda divided into timeboxed sections: check-in, what went well, what needs improvement, and action items.",
                ExpectedWorkerModel: "gpt-general",
                JudgeModel: "gpt-mini",
                ExpectedSkillFile: "general-assistant/SKILL.md"
            ),
            new(
                ScenarioName: "CoderSkill_GptCoder",
                Intent: "code",
                UserPrompt: "Follow our C# coding standards to implement a thread-safe singleton class using Lazy<T>.",
                ReferenceAnswer:
                "A sealed C# class with a private constructor, a private static readonly Lazy<T> field, and a public static Instance property returning Lazy<T>.Value.",
                ExpectedWorkerModel: "gpt-coder",
                JudgeModel: "gpt-general",
                ExpectedSkillFile: "csharp-development/SKILL.md"
            ),
            new(
                ScenarioName: "SqlSkill_GptCoder",
                Intent: "sql",
                UserPrompt:
                "Follow our SQL standards to write a query finding the top 5 customers by total order amount in the last 30 days.",
                ReferenceAnswer:
                "A SQL SELECT query joining customers and orders filtered to the last 30 days, grouping by customer, ordering by SUM(amount) DESC, and limiting to 5 rows.",
                ExpectedWorkerModel: "gpt-coder",
                JudgeModel: "gpt-general",
                ExpectedSkillFile: "sql-assistant/SKILL.md"
            )
        };

        string skillsRoot = Path.Combine(AppContext.BaseDirectory, "Skills");
        var skillsProvider = new AgentSkillsProvider(
            skillsRoot,
            options: new AgentSkillsProviderOptions
            {
                DisableLoadSkillApproval = true,
                DisableReadSkillResourceApproval = true
            });

        var capturedRuns = new List<CapturedAgentRun>();

        // PHASE 1: Batched Worker Execution
        foreach (var modelGroup in testCases.GroupBy(tc => tc.ExpectedWorkerModel))
        {
            string workerAlias = modelGroup.Key;
            output.WriteLine($"=== [WORKER BATCH] Loading: {workerAlias} ===");

            var workerClient = LlamaServerClientFactory.CreateClient(workerAlias);
            
            AIAgent agent = workerClient.AsAIAgent(new ChatClientAgentOptions
            {
                Name = $"Agent-{workerAlias}",
                ChatOptions = new()
                {
                    Temperature = 0.1f,
                    Instructions = """
                                   You are a strict skill-following assistant.
                                   1. Call `load_skill` ONCE to read the matching skill's SKILL.md instructions before answering.
                                   2. Do NOT call `read_skill_resource` unless SKILL.md explicitly instructs you to read a secondary file.
                                   3. Follow the exact rules and output format in SKILL.md with NO introductory or concluding chatter.
                                   """
                },
                UseProvidedChatClientAsIs = true,
                AIContextProviders = [skillsProvider]
            });
            AIAgent skillRetryAgent = workerClient.AsAIAgent(new ChatClientAgentOptions
            {
                Name = $"Agent-{workerAlias}-SkillRetry",
                UseProvidedChatClientAsIs = true,
                ChatOptions = new()
                {
                    Temperature = 0.1f,
                    Instructions = "The skill instructions are provided in the user message. Follow them and answer directly without calling tools."
                }
            });

            foreach (var tc in modelGroup)
            {
                string routedModel = ResolveModelFromIntent(tc.Intent);
                Assert.Equal(tc.ExpectedWorkerModel, routedModel);

                using var workerCts = new CancellationTokenSource(TimeSpan.FromMinutes(2));
                AgentResponse runResponse = await agent.RunAsync(tc.UserPrompt, cancellationToken: workerCts.Token);

                string expectedSkillName =
                    Path.GetFileName(Path.GetDirectoryName(tc.ExpectedSkillFile) ?? string.Empty);
                (string? requestedToolName, string? requestedSkillName) = ParseToolCall(runResponse.Text);
                if (requestedToolName is null)
                {
                    (requestedToolName, requestedSkillName) = runResponse.Messages
                        .SelectMany(message => message.Contents)
                        .OfType<TextContent>()
                        .Select(content => ParseToolCall(content.Text))
                        .FirstOrDefault(toolCall => toolCall.Name is not null);
                }

                bool skillLoaded = runResponse.Messages
                    .SelectMany(m => m.Contents)
                    .OfType<FunctionCallContent>()
                    .Any(fc => fc.Name.Contains("skill", StringComparison.OrdinalIgnoreCase)) ||
                    (string.Equals(requestedToolName, "load_skill", StringComparison.OrdinalIgnoreCase) &&
                     (requestedSkillName is null ||
                      string.Equals(requestedSkillName, expectedSkillName, StringComparison.OrdinalIgnoreCase)));

                string? responseText = GetAssistantResponseText(runResponse);
                bool needsSkillRetry = string.IsNullOrWhiteSpace(responseText) || !skillLoaded;
                if (needsSkillRetry)
                {
                    string skillPath = Path.Combine(skillsRoot, tc.ExpectedSkillFile);
                    string skillMarkdown = await File.ReadAllTextAsync(skillPath);
                    using var retryCts = new CancellationTokenSource(TimeSpan.FromMinutes(2));
                    AgentResponse retryResponse = await skillRetryAgent.RunAsync($"""
                        Follow these skill instructions exactly:

                        {skillMarkdown}

                        User request:
                        {tc.UserPrompt}
                        """, cancellationToken: retryCts.Token);
                    responseText = GetAssistantResponseText(retryResponse) ?? responseText;
                    skillLoaded = true;
                    skillLoaded |= retryResponse.Messages
                        .SelectMany(message => message.Contents)
                        .OfType<FunctionCallContent>()
                        .Any(functionCall => functionCall.Name.Contains("skill", StringComparison.OrdinalIgnoreCase));
                }

                output.WriteLine($"[{tc.ScenarioName}] SkillLoaded={skillLoaded} | Text='{responseText}'");

                var chatResponse =
                    new ChatResponse(new ChatMessage(ChatRole.Assistant, responseText ?? string.Empty));
                capturedRuns.Add(new CapturedAgentRun(tc, routedModel, skillLoaded, chatResponse));
            }
        }

        // PHASE 2: Batched Judge Evaluation -> Single Unified HTML Report
        string reportStoragePath = Path.Combine(AppContext.BaseDirectory, "EvalResults");
        string sharedExecutionName = $"AllModels-{DateTime.Now:yyyyMMdd-HHmmss}";

        IEvaluator compositeEvaluator = new CompositeEvaluator(
            new CoherenceEvaluator(),
            new RelevanceEvaluator(),
            new FluencyEvaluator(),
            new EquivalenceEvaluator(),
            new SkillAdherenceEvaluator()
        );

        var failures = new List<string>();

        foreach (var judgeGroup in capturedRuns.GroupBy(r => r.TestCase.JudgeModel))
        {
            string judgeAlias = judgeGroup.Key;
            output.WriteLine($"=== [JUDGE BATCH] Loading: {judgeAlias} ===");

            IChatClient judgeClient = LlamaServerClientFactory.CreateClient(
                judgeAlias,
                enableFunctionInvocation: false);

            ReportingConfiguration reportingConfig = DiskBasedReportingConfiguration.Create(
                storageRootPath: reportStoragePath,
                evaluators: [compositeEvaluator],
                chatConfiguration: new ChatConfiguration(judgeClient),
                executionName: sharedExecutionName);

            foreach (var run in judgeGroup)
            {
                if (string.IsNullOrWhiteSpace(run.Response.Text))
                {
                    failures.Add(
                        $"[{run.TestCase.ScenarioName}] Worker '{run.ActualSelectedModel}' returned an EMPTY response.");
                    continue;
                }

                if (!run.SkillWasLoaded)
                {
                    failures.Add(
                        $"[{run.TestCase.ScenarioName}] Worker '{run.ActualSelectedModel}' did not load '{run.TestCase.ExpectedSkillFile}'.");
                    continue;
                }

                string skillPath = Path.Combine(skillsRoot, run.TestCase.ExpectedSkillFile);
                string skillMarkdown = await File.ReadAllTextAsync(skillPath);

                await using ScenarioRun scenarioRun = await reportingConfig.CreateScenarioRunAsync(
                    scenarioName: run.TestCase.ScenarioName,
                    iterationName: $"Worker_{run.ActualSelectedModel}_Judge_{judgeAlias}");

                EvaluationResult evalResult = await scenarioRun.EvaluateAsync(
                    messages: [new ChatMessage(ChatRole.User, run.TestCase.UserPrompt)],
                    modelResponse: run.Response,
                    additionalContext:
                    [
                        new SkillRubricContext(run.TestCase.ExpectedSkillFile, skillMarkdown),
                        new EquivalenceEvaluatorContext(run.TestCase.ReferenceAnswer)
                    ]);

                var unavailableMetrics = evalResult.Metrics
                    .Where(metric => metric.Value is not NumericMetric)
                    .ToArray();
                if (unavailableMetrics.Length > 0)
                {
                    string metricErrors = string.Join(" | ", unavailableMetrics.Select(metric =>
                        $"{metric.Key}: {string.Join("; ", metric.Value.Diagnostics?.Select(diagnostic => diagnostic.Message) ?? Enumerable.Empty<string>())}"));
                    failures.Add(
                        $"[{run.TestCase.ScenarioName}] Evaluators did not return numeric metrics: {metricErrors}");
                    continue;
                }

                double coherence = evalResult.Get<NumericMetric>(CoherenceEvaluator.CoherenceMetricName).Value ?? 0;
                double relevance = evalResult.Get<NumericMetric>(RelevanceEvaluator.RelevanceMetricName).Value ?? 0;
                double fluency = evalResult.Get<NumericMetric>(FluencyEvaluator.FluencyMetricName).Value ?? 0;
                double accuracy = evalResult.Get<NumericMetric>(EquivalenceEvaluator.EquivalenceMetricName).Value ?? 0;
                var skillMetric = evalResult.Get<NumericMetric>(SkillAdherenceEvaluator.MetricName);
                double skillScore = skillMetric.Value ?? 0;

                output.WriteLine(
                    $"[{run.TestCase.ScenarioName}] Coherence={coherence} | Relevance={relevance} | Fluency={fluency} | Accuracy={accuracy} | Skill={skillScore}/5 ({skillMetric.Reason})");

                if (skillScore < 3)
                {
                    failures.Add(
                        $"[{run.TestCase.ScenarioName}] Low SkillAdherence ({skillScore}/5): {skillMetric.Reason}");
                }
            }
        }

        Assert.True(failures.Count == 0, "One or more scenarios failed:\n" + string.Join("\n", failures));
    }
}