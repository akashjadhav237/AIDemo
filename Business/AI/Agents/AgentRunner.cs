using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace AIApp.Business.AI.Agents;

public sealed class AgentRunner(AIAgent agent) : IAgentRunner
{
    public IAsyncEnumerable<AgentResponseUpdate> RunStreamingAsync(
        IReadOnlyList<ChatMessage> messages,
        ChatClientAgentRunOptions? options,
        CancellationToken cancellationToken)
    {
        return agent.RunStreamingAsync(
            messages,
            session: null,
            options: options,
            cancellationToken: cancellationToken);
    }

    public async Task<string> RunAsync(string message, CancellationToken cancellationToken)
    {
        var response = await agent.RunAsync(message, cancellationToken: cancellationToken);
        return response.Text;
    }
}