using System.Net.Http.Json;
using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text.Json;
using AiDocSearch.Common.Chat;

namespace AiDocSearch.Web.Services;

/// <summary>Typed client for POST /api/chat; yields SSE events as they arrive.</summary>
// Development only: sends X-User-Id so the API's dev header authentication identifies the caller.
public sealed class ChatApiClient(HttpClient http)
{
    /// <summary>camelCase JSON matching the API's SSE payloads.</summary>
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Streams "token" events then a "final" event (see ChatStreamEvent). HTTP errors are surfaced as a single "error" event instead of
    /// an exception so the UI can display them. Headers-only read lets tokens flow before the response completes.
    /// </summary>
    public async IAsyncEnumerable<ChatStreamEvent> StreamAsync(string userId, ChatRequest request, [EnumeratorCancellation] CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/chat") { Content = JsonContent.Create(request) };
        req.Headers.Add("X-User-Id", userId);
        using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!resp.IsSuccessStatusCode)
        {
            yield return new ChatStreamEvent(ChatStreamEvent.Error, $"{(int)resp.StatusCode}: {await resp.Content.ReadAsStringAsync(ct)}");
            yield break;
        }

        await using var stream = await resp.Content.ReadAsStreamAsync(ct);
        await foreach (var item in SseParser.Create(stream).EnumerateAsync(ct))
        {
            var e = JsonSerializer.Deserialize<ChatStreamEvent>(item.Data, Json);
            if (e is not null) yield return e;
        }
    }
}