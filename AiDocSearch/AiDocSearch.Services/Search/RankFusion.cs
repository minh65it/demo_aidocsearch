namespace AiDocSearch.Services.Search;

public static class RankFusion
{
    // Reciprocal Rank Fusion: score(d) = sum over lists of 1 / (k + rank). Ranks are 1-based.
    public static IReadOnlyList<(long Id, double Score)> Fuse(IEnumerable<IReadOnlyList<long>> rankedLists, int k = 60)
    {
        var scores = new Dictionary<long, double>();
        foreach (var list in rankedLists)
            for (var i = 0; i < list.Count; i++)
                scores[list[i]] = scores.GetValueOrDefault(list[i]) + 1.0 / (k + i + 1);
        return scores.OrderByDescending(p => p.Value).ThenBy(p => p.Key).Select(p => (p.Key, p.Value)).ToList();
    }
}

public interface IReranker
{
    IReadOnlyList<ChunkHit> Rerank(string query, IReadOnlyList<ChunkHit> candidates);
}

// Simple reranker: boosts candidates by query-term overlap while keeping the fused order as tie-breaker.
public sealed class TermOverlapReranker : IReranker
{
    public IReadOnlyList<ChunkHit> Rerank(string query, IReadOnlyList<ChunkHit> candidates)
    {
        var terms = query.ToLowerInvariant().Split([' ', '\t', '\n', ',', '.', '?', '!', ';', ':'], StringSplitOptions.RemoveEmptyEntries)
            .Where(t => t.Length > 2).Distinct().ToArray();
        if (terms.Length == 0) return candidates;
        return candidates
            .Select((c, i) => (c, i, overlap: terms.Count(t => c.Content.Contains(t, StringComparison.OrdinalIgnoreCase)) / (double)terms.Length))
            .OrderByDescending(x => x.overlap).ThenBy(x => x.i)
            .Select(x => x.c).ToList();
    }
}