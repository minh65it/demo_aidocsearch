namespace AiDocSearch.Services.Search;

/// <summary>Merges ranked lists from different retrievers into one ranking.</summary>
public static class RankFusion
{
    // Reciprocal Rank Fusion: score(d) = sum over lists of 1 / (k + rank). Ranks are 1-based.
    /// <summary>
    /// RRF uses ranks only, so incomparable scores (cosine similarity vs full-text rank) can be combined; items found by several
    /// lists rise. Ties are broken by id for deterministic output.
    /// </summary>
    /// <param name="rankedLists">Each list ordered best-first.</param>
    /// <param name="k">Smoothing constant.</param>
    /// <returns>Ids with fused scores, best first.</returns>
    public static IReadOnlyList<(long Id, double Score)> Fuse(IEnumerable<IReadOnlyList<long>> rankedLists, int k = 60)
    {
        var scores = new Dictionary<long, double>();
        foreach (var list in rankedLists)
            for (var i = 0; i < list.Count; i++)
                scores[list[i]] = scores.GetValueOrDefault(list[i]) + 1.0 / (k + i + 1);
        return scores.OrderByDescending(p => p.Value).ThenBy(p => p.Key).Select(p => (p.Key, p.Value)).ToList();
    }
}

/// <summary>Optional second-stage reorder of fused candidates.</summary>
public interface IReranker
{
    /// <summary>Returns the candidates reordered for the query.</summary>
    IReadOnlyList<ChunkHit> Rerank(string query, IReadOnlyList<ChunkHit> candidates);
}

// Simple reranker: boosts candidates by query-term overlap while keeping the fused order as tie-breaker.
public sealed class TermOverlapReranker : IReranker
{
    /// <summary>Orders by the fraction of query terms (longer than 2 chars) contained in the chunk; the stable index keeps fused order on ties. Returns input unchanged if the query has no usable terms.</summary>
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