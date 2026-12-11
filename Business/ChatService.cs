using System.Runtime.CompilerServices;
using AIApp.Business.AI.Agents;
using Microsoft.Extensions.AI;

namespace AIApp.Business;

public sealed class ChatService(IAgentRunner agent) : IChatService
{
    public async Task<string> GetReplyAsync(string message, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return await agent.RunAsync(message, cancellationToken);
    }

    public async IAsyncEnumerable<string> GetReplyStreamAsync(
        string message,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var messages = new[] { new ChatMessage(ChatRole.User, message) };

        await foreach (var update in agent.RunStreamingAsync(
                           messages,
                           options: null,
                           cancellationToken))
        {
            if (!string.IsNullOrEmpty(update.Text))
            {
                yield return update.Text;
            }
        }
    }
}