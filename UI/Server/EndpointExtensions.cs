using System.Text.Json;
using AIApp.Business;
using AIApp.Business.AI.Orchestration;
using AIApp.Shared;
using Contracts = AIApp.Shared.Contracts;

namespace AIApp.Server;

public static class EndpointExtensions
{
    public static WebApplication MapApiEndpoints(this WebApplication app)
    {
        app.MapGet("/api/weatherforecast", (IWeatherForecastService weatherForecastService) =>
            Results.Ok(weatherForecastService.GetForecasts()));

        app.MapPost("/api/v1/chat",
            async (ChatRequest request, IChatService chatService, CancellationToken cancellationToken) =>
            {
                if (string.IsNullOrWhiteSpace(request.Message))
                {
                    return Results.BadRequest(new { error = "A message is required." });
                }

                var reply = await chatService.GetReplyAsync(request.Message.Trim(), cancellationToken);
                return Results.Ok(new ChatResponse(reply));
            });

        app.MapPost("/api/v1/chat/stream", async (ChatRequest request, IChatService chatService, HttpContext context) =>
        {
            var cancellationToken = context.RequestAborted;
            if (string.IsNullOrWhiteSpace(request.Message))
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                await context.Response.WriteAsJsonAsync(new { error = "A message is required." }, cancellationToken);
                return;
            }

            context.Response.ContentType = "text/event-stream";
            context.Response.Headers.CacheControl = "no-cache";

            await foreach (var chunk in chatService.GetReplyStreamAsync(request.Message.Trim(), cancellationToken))
            {
                var data = JsonSerializer.Serialize(chunk);
                await context.Response.WriteAsync($"data: {data}\n\n", cancellationToken);
                await context.Response.Body.FlushAsync(cancellationToken);
            }
        });
        
        // The orchestrator yields events; NdJsonResult writes each one as a JSON line
        // and flushes. Cancellation comes from HttpContext.RequestAborted inside the result.
        app.MapPost("/api/v2/chat/stream", (
                Contracts.ChatRequest request,
                IChatOrchestrator orchestrator) =>
                Results.Extensions.NdJson(
                    orchestrator.StreamAsync(request, CancellationToken.None),
                    errorItem: ex => new Contracts.ChatStreamEvent("error", ex.Message)))
            .WithName("StreamChat")
            .WithTags("AI");

        return app;
    }
    
}