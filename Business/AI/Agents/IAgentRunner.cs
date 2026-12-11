using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace AIApp.Business.AI.Agents;

public interface IAgentRunner
{
    IAsyncEnumerable<AgentResponseUpdate> RunStreamingAsync(
        IReadOnlyList<ChatMessage> messages,
        ChatClientAgentRunOptions? options,
        CancellationToken cancellationToken);

    Task<string> RunAsync(string message, CancellationToken cancellationToken);
}