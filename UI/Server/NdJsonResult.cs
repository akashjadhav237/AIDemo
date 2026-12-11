using System.Buffers;
using System.Text.Json;

namespace AIApp.Server;

/// <summary>
/// Streams an <see cref="IAsyncEnumerable{T}"/> as newline-delimited JSON (NDJSON),
/// flushing after every item so the client receives each event immediately.
/// </summary>
public sealed class NdJsonResult<T>(
    IAsyncEnumerable<T> items,
    Func<Exception, T>? errorItem = null) : IResult
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task ExecuteAsync(HttpContext context)
    {
        var response = context.Response;
        var cancellationToken = context.RequestAborted;

        response.StatusCode = StatusCodes.Status200OK;
        response.ContentType = "application/x-ndjson; charset=utf-8";
        response.Headers.CacheControl = "no-cache";
        response.Headers.XContentTypeOptions = "nosniff";

        // Serialize straight into the response pipe: no intermediate strings.
        var output = response.BodyWriter;
        await using var json = new Utf8JsonWriter(output);

        async ValueTask WriteAsync(T item)
        {
            JsonSerializer.Serialize(json, item, JsonOptions);
            json.Flush();
            json.Reset();
            output.Write("\n"u8);
            await output.FlushAsync(cancellationToken);
        }

        try
        {
            await foreach (var item in items.WithCancellation(cancellationToken))
            {
                await WriteAsync(item);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Client disconnected or stopped generation.
        }
        catch (Exception ex) when (errorItem is not null)
        {
            // Headers are already sent, so the status code can't change.
            // Report the failure in-band so the client can display it.
            context.RequestServices
                .GetRequiredService<ILogger<NdJsonResult<T>>>()
                .LogError(ex, "NDJSON stream failed for {Path}", context.Request.Path);

            await WriteAsync(errorItem(ex));
        }
    }
}

public static class NdJsonResultExtensions
{
    /// <summary>Returns an <see cref="NdJsonResult{T}"/> for the given stream.</summary>
    public static NdJsonResult<T> NdJson<T>(
        this IResultExtensions _,
        IAsyncEnumerable<T> items,
        Func<Exception, T>? errorItem = null) => new(items, errorItem);
}
