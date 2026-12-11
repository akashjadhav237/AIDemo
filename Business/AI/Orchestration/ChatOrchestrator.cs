using AIApp.Business.AI.Agents;
using AIApp.Business.AI.Routing;
using AIApp.Shared.Contracts;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace AIApp.Business.AI.Orchestration;

public sealed class ChatOrchestrator(
    IAgentRunner agent,
    ModelRouter modelRouter,
    ILogger<ChatOrchestrator> logger)
    : IChatOrchestrator
{
    // Your llama.cpp router has --models-max 1.
    // Serialize generation requests initially to avoid
    // simultaneous requests switching model instances.
    private static readonly SemaphoreSlim ModelGate = new(1, 1);

    public async IAsyncEnumerable<ChatStreamEvent> StreamAsync(
        ChatRequest request,
        [System.Runtime.CompilerServices.EnumeratorCancellation]
        CancellationToken cancellationToken)
    {
        ValidateRequest(request);

        var lastUserMessage = request.Messages
            .Last(message => message.Role == "user");

        var selectedModel = ModelRouter.SelectModel(
            lastUserMessage.Content);

        logger.LogInformation(
            "Conversation {ConversationId}: selected model {Model}",
            request.ConversationId,
            selectedModel);

        yield return new ChatStreamEvent(
            Type: "metadata",
            Model: selectedModel);

        await ModelGate.WaitAsync(cancellationToken);

        try
        {
            var messages = request.Messages.Select(message =>
                    new ChatMessage(
                        message.Role == "user"
                            ? ChatRole.User
                            : ChatRole.Assistant,
                        message.Content))
                .ToList();

            var runOptions = new ChatClientAgentRunOptions(
                new ChatOptions
                {
                    ModelId = selectedModel,
                    Temperature = 0.2f
                });

            await foreach (var update in agent.RunStreamingAsync(
                               messages,
                               runOptions,
                               cancellationToken))
            {
                if (!string.IsNullOrEmpty(update.Text))
                {
                    yield return new ChatStreamEvent(
                        Type: "delta",
                        Content: update.Text);
                }
            }

            yield return new ChatStreamEvent("done");
        }
        finally
        {
            ModelGate.Release();
        }
    }

    private static void ValidateRequest(ChatRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.ConversationId))
            throw new ArgumentException("ConversationId is required.");

        if (request.Messages is null || request.Messages.Count == 0)
            throw new ArgumentException("Messages are required.");

        if (request.Messages.Count > 40)
            throw new ArgumentException("Too many messages.");

        foreach (var message in request.Messages)
        {
            if (message.Role is not ("user" or "assistant"))
                throw new ArgumentException("Unsupported message role.");

            if (message.Content is null || message.Content.Length > 16000)
                throw new ArgumentException("Invalid message content.");
        }

        if (!request.Messages.Any(m => m.Role == "user"))
            throw new ArgumentException("A user message is required.");
    }
}