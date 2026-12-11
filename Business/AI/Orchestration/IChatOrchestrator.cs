using AIApp.Shared.Contracts;

namespace AIApp.Business.AI.Orchestration;

public interface IChatOrchestrator
{
    IAsyncEnumerable<ChatStreamEvent> StreamAsync(
        ChatRequest request,
        CancellationToken cancellationToken);
}