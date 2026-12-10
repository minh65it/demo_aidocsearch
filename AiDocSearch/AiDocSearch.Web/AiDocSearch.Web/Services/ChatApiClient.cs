using System.Net.Http.Json;
using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text.Json;
using AiDocSearch.Common.Chat;

namespace AiDocSearch.Web.Services;

// Development only: sends X-User-Id so the API's dev header authentication identifies the caller.
public sealed class ChatApiClient(HttpClient http)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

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