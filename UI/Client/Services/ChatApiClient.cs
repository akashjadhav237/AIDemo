using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using AIApp.Shared.Contracts;

public sealed class ChatApiClient(HttpClient httpClient)
{
    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Streams chat events from the server as they arrive (NDJSON, one event per line).
    /// Consume with <c>await foreach</c>.
    /// </summary>
    public async IAsyncEnumerable<ChatStreamEvent> StreamAsync(
        ChatRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, "api/v2/chat/stream")
        {
            Content = JsonContent.Create(request)
        };

        using var response = await httpClient.SendAsync(
            httpRequest,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var reader = new StreamReader(stream);

        // Not JsonSerializer.DeserializeAsyncEnumerable(topLevelValues: true): it fills its
        // read buffer before parsing, which would hold back small deltas instead of
        // streaming them. Reading line by line hands over each event as soon as it arrives.
        while (await reader.ReadLineAsync(cancellationToken) is { } line)
        {
            if (string.IsNullOrWhiteSpace(line))
                continue;

            if (JsonSerializer.Deserialize<ChatStreamEvent>(line, JsonOptions) is { } item)
                yield return item;
        }
    }

    /// <summary>
    /// v1: legacy <c>IChatService</c> endpoint. Sends only the latest message (no history)
    /// and reads Server-Sent Events of the form <c>data: "chunk"</c>. Each chunk is mapped to a
    /// v2 <see cref="ChatStreamEvent"/> so callers can handle both versions the same way.
    /// </summary>
    public async IAsyncEnumerable<ChatStreamEvent> StreamV1Async(
        string message,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, "api/v1/chat/stream")
        {
            Content = JsonContent.Create(new AIApp.Shared.ChatRequest(message))
        };

        using var response = await httpClient.SendAsync(
            httpRequest,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var reader = new StreamReader(stream);

        const string prefix = "data: ";
        while (await reader.ReadLineAsync(cancellationToken) is { } line)
        {
            if (!line.StartsWith(prefix, StringComparison.Ordinal))
                continue;

            var chunk = JsonSerializer.Deserialize<string>(line.AsSpan(prefix.Length));
            if (!string.IsNullOrEmpty(chunk))
                yield return new ChatStreamEvent("delta", chunk);
        }

        yield return new ChatStreamEvent("done");
    }
}
