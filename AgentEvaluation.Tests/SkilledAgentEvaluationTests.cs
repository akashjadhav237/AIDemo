using AIApp.Business.AI.Routing;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.AI.Evaluation;
using Xunit;
using Xunit.Abstractions;

namespace AgentEvaluation.Tests;

public class SkilledAgentEvaluationTests(ITestOutputHelper output)
{
    private record AgentTestCase(
        string Id,
        string Intent,
        string UserPrompt,
        string ExpectedWorkerModel,
        string JudgeModel,
        string ExpectedSkillFile);

    private record CapturedAgentRun(
        AgentTestCase TestCase,
        string ActualSelectedModel,
        bool SkillWasLoaded,
        ChatResponse Response);

    // Replace this stub with your actual intent-to-model router from your main project
    private static string ResolveModelFromIntent(string intent) => intent switch
    {
        "code" => "gpt-coder",
        "general" => "gpt-general",
        _ => "gpt-mini"
    };

    //[Fact]
    public async Task EvaluateSkilledAgent_BatchedByModel_PassesJudgeThreshold()
    {
        // 1. Define test cases across your 3 models and cross-model judges
        var testCases = new List<AgentTestCase>
        {
            new("TC-01", "mini", "Summarize: Meeting at 10am about Q4 budget.", "gpt-mini", "gpt-general", "summarizer/SKILL.md"),
            new("TC-02", "general", "Draft a polite follow-up email to a client.", "gpt-general", "gpt-mini", "email-writer/SKILL.md"),
            new("TC-03", "code", "Write a C# thread-safe singleton class.", "gpt-coder", "gpt-general", "csharp-coder/SKILL.md")
        };

        string skillsRoot = Path.Combine(AppContext.BaseDirectory, "Skills");
        var skillsProvider = new AgentSkillsProvider(skillsRoot,
            options: new AgentSkillsProviderOptions
            {
                DisableLoadSkillApproval = true, // Executes load_skill automatically without pausing
                DisableReadSkillResourceApproval = true
            });
        var capturedRuns = new List<CapturedAgentRun>();

        // 2. PHASE 1: Batch Worker Runs by Model (minimizes llama-server reloads)
        foreach (var modelGroup in testCases.GroupBy(tc => tc.ExpectedWorkerModel))
        {
            string workerAlias = modelGroup.Key;
            output.WriteLine($"--- Loading Worker Model: {workerAlias} ---");

            IChatClient workerClient = LlamaServerClientFactory.CreateClient(workerAlias);
            
            AIAgent agent = workerClient.AsAIAgent(new ChatClientAgentOptions
            {
                Name = $"Agent-{workerAlias}",
                ChatOptions = new() { Instructions = "Always load and follow the relevant file skill." },
                AIContextProviders = [skillsProvider]
            });

            foreach (var tc in modelGroup)
            {
                //string routedModel = ResolveModelFromIntent(tc.Intent);
                var routedModel = ModelRouter.SelectModel(tc.Intent);
                Assert.Equal(tc.ExpectedWorkerModel, routedModel);
                //Call AI agent
                AgentResponse runResponse = await agent.RunAsync(tc.UserPrompt);
                
                //Log skill loaded
                output.WriteLine($"[{tc.Id}] SkillsDir exists: {Directory.Exists(skillsRoot)} | Files: {string.Join(", ", Directory.GetFiles(skillsRoot, "*.md", SearchOption.AllDirectories).Select(Path.GetFileName))}");

                foreach (var msg in runResponse.Messages)
                {
                    foreach (var content in msg.Contents)
                    {
                        output.WriteLine($"[{tc.Id}] Role={msg.Role} | ContentType={content.GetType().Name} | Value={content}");
                    }
                }
                
                // Deterministic check: verify a skill tool call occurred in message history
                bool skillLoaded = runResponse.Messages
                    .SelectMany(m => m.Contents)
                    .OfType<FunctionCallContent>()
                    .Any(fc => fc.Name.Contains("skill", StringComparison.OrdinalIgnoreCase));

                var chatResponse = new ChatResponse(new ChatMessage(ChatRole.Assistant, runResponse.Text));
                capturedRuns.Add(new CapturedAgentRun(tc, routedModel, skillLoaded, chatResponse));
            }
        }

        // 3. PHASE 2: Batch Judge Runs by Judge Model
        var evaluator = new SkillAdherenceEvaluator();

        foreach (var judgeGroup in capturedRuns.GroupBy(r => r.TestCase.JudgeModel))
        {
            string judgeAlias = judgeGroup.Key;
            output.WriteLine($"--- Loading Judge Model: {judgeAlias} ---");

            IChatClient judgeClient = LlamaServerClientFactory.CreateClient(judgeAlias);
            var judgeConfig = new ChatConfiguration(judgeClient);

            foreach (var run in judgeGroup)
            {
                // Fail fast if the worker model never triggered the file skill
                Assert.True(run.SkillWasLoaded, $"[{run.TestCase.Id}] Worker '{run.ActualSelectedModel}' did not load '{run.TestCase.ExpectedSkillFile}'.");

                string skillPath = Path.Combine(skillsRoot, run.TestCase.ExpectedSkillFile);
                string skillMarkdown = await File.ReadAllTextAsync(skillPath);

                EvaluationResult evalResult = await evaluator.EvaluateAsync(
                    messages: [new ChatMessage(ChatRole.User, run.TestCase.UserPrompt)],
                    modelResponse: run.Response,
                    chatConfiguration: judgeConfig,
                    additionalContext: [new SkillRubricContext(run.TestCase.ExpectedSkillFile, skillMarkdown)]);

                var metric = evalResult.Get<NumericMetric>(SkillAdherenceEvaluator.MetricName);
                output.WriteLine($"[{run.TestCase.Id}] Worker: {run.ActualSelectedModel} | Judge: {judgeAlias} | Score: {metric.Value}/5 | Reason: {metric.Reason}");

                Assert.True(metric.Value >= 4, $"[{run.TestCase.Id}] Failed Judge check ({metric.Value}/5): {metric.Reason}");
            }
        }
    }
}
