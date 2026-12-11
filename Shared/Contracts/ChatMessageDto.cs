namespace AIApp.Shared.Contracts;

public sealed record ChatMessageDto(
    string Role,
    string Content);