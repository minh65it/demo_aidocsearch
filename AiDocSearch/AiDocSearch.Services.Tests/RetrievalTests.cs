using AiDocSearch.Common.Search;
using AiDocSearch.Services.Evaluation;
using AiDocSearch.Services.Search;

namespace AiDocSearch.Services.Tests;

/// <summary>Retrieval quality tests (recall) over a small fake corpus.</summary>
public class RetrievalTests
{
    [Fact]
    public void Rrf_prefers_items_ranked_in_both_lists()
    {
        var fused = RankFusion.Fuse([[1, 2, 3], [3, 4, 1]], 60);
        Assert.Equal(1, fused[0].Id); // rank 1 + rank 3
        Assert.Equal(new long[] { 1, 3 }, fused.Take(2).Select(f => f.Id).Order().ToArray());
        Assert.Equal(4, fused.Count);
    }

    [Fact]
    public void Full_text_query_filters_owner_in_sql()
    {
        var q = SearchQueryBuilder.BuildFullText("Alice", "vpn", 10);
        Assert.Contains(SearchQueryBuilder.OwnerFilter, q.Sql);
        Assert.Contains(q.Parameters, p => p.ParameterName == "@userId" && (string)p.Value! == "alice");
    }

    [Fact]
    public void Reranker_boosts_term_overlap()
    {
        ChunkHit H(int id, string c) => new(new SearchResultItem(id, id, "f", "p", null, null, c, 0.5), c);
        var r = new TermOverlapReranker().Rerank("vpn setup procedure", [H(1, "unrelated"), H(2, "the vpn setup procedure")]);
        Assert.Equal(2, r[0].Item.ChunkId);
    }

    private sealed class CorpusSearch : ISearchService
    {
        private readonly (string File, string Text)[] _docs =
        [
            ("hr-policy.md", "employees get 25 vacation days"),
            ("it-guide.md", "vpn setup procedure for laptops"),
            ("finance.md", "travel expenses approved by the manager")
        ];
        public Task<SearchResponse> SearchAsync(string userId, SearchRequest request, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<DocumentSummary>> ListDocumentsAsync(string userId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<ChunkHit>> RetrieveAsync(string userId, string query, int top, double minScore, CancellationToken ct = default)
        {
            var terms = query.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            IReadOnlyList<ChunkHit> r = _docs.Select((d, i) => (d, i, score: terms.Count(t => d.Text.Contains(t)) / (double)terms.Length))
                .OrderByDescending(x => x.score).Take(top)
                .Select(x => new ChunkHit(new SearchResultItem(x.i, x.i, x.d.File, x.d.File, null, null, x.d.Text, x.score), x.d.Text)).ToList();
            return Task.FromResult(r);
        }
    }

    [Fact]
    public async Task Evaluation_harness_computes_recall_at_k()
    {
        var golden = RecallEvaluator.LoadGolden(File.ReadAllText("golden.json"));
        var report = await RecallEvaluator.EvaluateAsync(new CorpusSearch(), "alice", golden, k: 1);
        Assert.Equal(3, report.Questions);
        Assert.True(report.RecallAtK >= 0.66, $"recall {report.RecallAtK}");
    }
}