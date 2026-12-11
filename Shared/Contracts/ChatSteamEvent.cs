namespace AIApp.Shared.Contracts;

public sealed record ChatStreamEvent(
    string Type,
    string? Content = null,
    string? Model = null);