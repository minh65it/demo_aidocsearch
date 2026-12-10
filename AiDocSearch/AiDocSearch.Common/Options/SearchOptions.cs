namespace AiDocSearch.Common.Options;

/// <summary>Search settings ("Search" section).</summary>
public class SearchOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "Search";

    // Vector + full-text merged with Reciprocal Rank Fusion. Falls back to vector-only when no full-text index exists (e.g. LocalDB).
    public bool HybridEnabled { get; set; } = true;
    /// <summary>Candidates taken from the vector query before fusion.</summary>
    public int VectorTopK { get; set; } = 30;
    /// <summary>Candidates taken from the full-text query before fusion.</summary>
    public int FullTextTopK { get; set; } = 30;
    /// <summary>RRF smoothing constant k in 1/(k+rank); larger values flatten rank differences.</summary>
    public int RrfK { get; set; } = 60;
    // Optional reranking of the fused candidates; off by default.
    public bool RerankEnabled { get; set; }
}