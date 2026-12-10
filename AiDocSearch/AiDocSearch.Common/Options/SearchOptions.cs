namespace AiDocSearch.Common.Options;

public class SearchOptions
{
    public const string SectionName = "Search";

    // Vector + full-text merged with Reciprocal Rank Fusion. Falls back to vector-only when no full-text index exists (e.g. LocalDB).
    public bool HybridEnabled { get; set; } = true;
    public int VectorTopK { get; set; } = 30;
    public int FullTextTopK { get; set; } = 30;
    public int RrfK { get; set; } = 60;
    // Optional reranking of the fused candidates; off by default.
    public bool RerankEnabled { get; set; }
}