using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text.Json;
using AiDocSearch.API.Auth;
using AiDocSearch.Common.Chat;
using AiDocSearch.Ingestion.Embeddings;
using AiDocSearch.Services.Chat;

namespace AiDocSearch.API.Endpoints;

/// <summary>Minimal-API chat endpoints (RAG answers, streamed over Server-Sent Events or returned whole).</summary>
public static class ChatEndpoints
{
    /// <summary>camelCase JSON used for SSE event payloads.</summary>
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Maps POST /api/chat (SSE) and POST /api/chat/complete (JSON). The user id comes from the auth claim only.
    /// Retrieval runs before the stream starts so an unconfigured Azure OpenAI yields a normal 503 instead of a broken stream.
    /// </summary>
    public static IEndpointRouteBuilder MapChatEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/chat").RequireAuthorization(DevHeaderDefaults.PolicyName);

        // Streams "token" events followed by one "final" event (answer, citations, related documents).
        api.MapPost("/", async (ChatRequest request, HttpContext http, IRagService rag, CancellationToken ct) =>
        {
            var userId = http.User.GetUserId();
            if (userId is null) return Results.Unauthorized();
            if (string.IsNullOrWhiteSpace(request.Message)) return Results.BadRequest("Message is required.");

            RagContext context;
            try { context = await rag.RetrieveAsync(userId, request, ct); }
            catch (AzureOpenAINotConfiguredException ex) { return Results.Problem(ex.Message, statusCode: StatusCodes.Status503ServiceUnavailable); }

            return TypedResults.ServerSentEvents(Stream(rag, context, ct));
        });

        // Same pipeline without streaming.
        api.MapPost("/complete", async (ChatRequest request, HttpContext http, IRagService rag, CancellationToken ct) =>
        {
            var userId = http.User.GetUserId();
            if (userId is null) return Results.Unauthorized();
            if (string.IsNullOrWhiteSpace(request.Message)) return Results.BadRequest("Message is required.");
            try { return Results.Ok(await rag.AnswerAsync(userId, request, ct)); }
            catch (AzureOpenAINotConfiguredException ex) { return Results.Problem(ex.Message, statusCode: StatusCodes.Status503ServiceUnavailable); }
        });

        return app;
    }

    /// <summary>Adapts RAG stream events to SSE items: the SSE event name is the event type ("token"/"final") and the data is its JSON.</summary>
    private static async IAsyncEnumerable<SseItem<string>> Stream(IRagService rag, RagContext context, [EnumeratorCancellation] CancellationToken ct)
    {
        await foreach (var e in rag.StreamAnswerAsync(context, ct))
            yield return new SseItem<string>(JsonSerializer.Serialize(e, Json), e.Type);
    }
}