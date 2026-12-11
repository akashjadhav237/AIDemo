using System.ClientModel;
using System.Text.Json.Serialization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.AI.Evaluation;
using OpenAI;

namespace AgentEvaluation.Tests;

public static class LlamaServerClientFactory
{
    public static IChatClient CreateClient(
        string modelAlias,
        string endpointUrl = "http://localhost:8080/v1",
        bool enableFunctionInvocation = true)
    {
        var openAiClient = new OpenAIClient(
            credential: new ApiKeyCredential("no-key-required"),
            options: new OpenAIClientOptions
            {
                Endpoint = new Uri(endpointUrl),
                NetworkTimeout = TimeSpan.FromMinutes(2)
            });

        var builder = openAiClient
            .GetChatClient(modelAlias)
            .AsIChatClient()
            .AsBuilder();

        if (enableFunctionInvocation)
        {
            builder.UseFunctionInvocation(configure: options =>
            {
                options.MaximumIterationsPerRequest = 3;
            });
        }

        return builder.Build();
    }
}

public sealed record JudgeVerdict(
    [property: JsonPropertyName("score")] int Score,
    [property: JsonPropertyName("passed")] bool Passed,
    [property: JsonPropertyName("reason")] string Reason);

public sealed class SkillRubricContext(string skillName, string skillMarkdown)
    : EvaluationContext(name: "SkillRubric", content: skillMarkdown)
{
    public string SkillName { get; } = skillName;
    public string SkillMarkdown { get; } = skillMarkdown;
}

public sealed class SkillAdherenceEvaluator : IEvaluator
{
    public const string MetricName = "SkillAdherence";
    public IReadOnlyCollection<string> EvaluationMetricNames => [MetricName];

    public async ValueTask<EvaluationResult> EvaluateAsync(
        IEnumerable<ChatMessage> messages,
        ChatResponse modelResponse,
        ChatConfiguration? chatConfiguration = null,
        IEnumerable<EvaluationContext>? additionalContext = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(chatConfiguration);

        var rubric = additionalContext?.OfType<SkillRubricContext>().FirstOrDefault()
            ?? throw new InvalidOperationException("SkillRubricContext is required.");

        var userPrompt = messages.LastOrDefault(m => m.Role == ChatRole.User)?.Text ?? string.Empty;

        var judgePrompt = $$"""
            You are a strict QA Judge evaluating an AI agent's compliance with a file-based skill.

            [SKILL: {{rubric.SkillName}}]
            {{rubric.SkillMarkdown}}

            [USER REQUEST]
            {{userPrompt}}

            [AGENT RESPONSE]
            {{modelResponse.Text}}

            Score from 1 to 5 how strictly the agent followed all rules and formatting in the SKILL.md instructions.
            """;

        var options = new ChatOptions
        {
            Temperature = 0f,
            MaxOutputTokens = 256
        };

        // Enforces JSON schema on llama-server so 3B models never break JSON syntax
        ChatResponse<JudgeVerdict> judgeReply = await chatConfiguration.ChatClient
            .GetResponseAsync<JudgeVerdict>(judgePrompt, options, cancellationToken: cancellationToken);

        JudgeVerdict verdict = judgeReply.Result
            ?? throw new InvalidOperationException("Judge failed to return a structured verdict.");

        var metric = new NumericMetric(MetricName, value: verdict.Score, reason: verdict.Reason)
        {
            Interpretation = new EvaluationMetricInterpretation(
                rating: verdict.Passed ? EvaluationRating.Good : EvaluationRating.Unacceptable,
                failed: !verdict.Passed,
                reason: verdict.Reason)
        };

        return new EvaluationResult(metric);
    }
}
