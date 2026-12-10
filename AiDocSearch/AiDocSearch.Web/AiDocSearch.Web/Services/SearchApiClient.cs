using System.Net.Http.Json;
using AiDocSearch.Common.Search;

namespace AiDocSearch.Web.Services;

// Development only: sends X-User-Id so the API's dev header authentication identifies the caller.
public sealed class SearchApiClient(HttpClient http)
{
    public async Task<(SearchResponse? Response, string? Error)> SearchAsync(string userId, string query, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/search") { Content = JsonContent.Create(new SearchRequest(query)) };
        req.Headers.Add("X-User-Id", userId);
        using var resp = await http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return (null, $"{(int)resp.StatusCode}: {await resp.Content.ReadAsStringAsync(ct)}");
        return (await resp.Content.ReadFromJsonAsync<SearchResponse>(ct), null);
    }

    public async Task<IReadOnlyList<DocumentSummary>> GetDocumentsAsync(string userId, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, "/api/documents");
        req.Headers.Add("X-User-Id", userId);
        using var resp = await http.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
        return await resp.Content.ReadFromJsonAsync<List<DocumentSummary>>(ct) ?? [];
    }
}