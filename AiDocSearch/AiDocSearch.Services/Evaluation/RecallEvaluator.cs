using System.Text.Json;
using AiDocSearch.Services.Search;

namespace AiDocSearch.Services.Evaluation;

/// <summary>A question with the file names that should appear in its results.</summary>
public sealed record GoldenQuestion(string Question, string[] ExpectedFiles);
/// <summary>Result of an evaluation run: recall@K and the questions that missed.</summary>
public sealed record EvaluationReport(int K, int Questions, double RecallAtK, IReadOnlyList<string> Misses);

// Offline evaluation: for each golden question run retrieval as the given user and check whether an expected
// file appears in the top K results (recall@K).
public static class RecallEvaluator
{
    /// <summary>Parses a JSON array of golden questions (camelCase); returns an empty list for null.</summary>
    public static IReadOnlyList<GoldenQuestion> LoadGolden(string json) =>
        JsonSerializer.Deserialize<List<GoldenQuestion>>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? [];

    /// <summary>Runs every golden question through retrieval as <paramref name="userId"/> (so isolation rules apply) and computes recall@<paramref name="k"/>.</summary>
    public static async Task<EvaluationReport> EvaluateAsync(ISearchService search, string userId, IReadOnlyList<GoldenQuestion> golden, int k, double minScore = 0, CancellationToken ct = default)
    {
        var hits = 0;
        var misses = new List<string>();
        foreach (var g in golden)
        {
            var results = await search.RetrieveAsync(userId, g.Question, k, minScore, ct);
            var found = results.Take(k).Any(r => g.ExpectedFiles.Contains(r.Item.FileName, StringComparer.OrdinalIgnoreCase));
            if (found) hits++; else misses.Add(g.Question);
        }
        return new EvaluationReport(k, golden.Count, golden.Count == 0 ? 0 : (double)hits / golden.Count, misses);
    }
}