using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text.Json;
using AiDocSearch.API.Auth;
using AiDocSearch.Common.Chat;
using AiDocSearch.Ingestion.Embeddings;
using AiDocSearch.Services.Chat;

namespace AiDocSearch.API.Endpoints;

public static class ChatEndpoints
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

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

    private static async IAsyncEnumerable<SseItem<string>> Stream(IRagService rag, RagContext context, [EnumeratorCancellation] CancellationToken ct)
    {
        await foreach (var e in rag.StreamAnswerAsync(context, ct))
            yield return new SseItem<string>(JsonSerializer.Serialize(e, Json), e.Type);
    }
}