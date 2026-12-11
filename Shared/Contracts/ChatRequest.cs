
namespace AIApp.Shared.Contracts;

public sealed record ChatRequest(
    string ConversationId,
    List<ChatMessageDto> Messages);