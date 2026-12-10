using AiDocSearch.Common;
using AiDocSearch.Common.Options;
using AiDocSearch.Common.Search;
using AiDocSearch.Ingestion.Telemetry;
using AiDocSearch.Data;
using AiDocSearch.Ingestion.Embeddings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AiDocSearch.Services.Search;

/// <summary>A retrieved chunk: the display item (with snippet) and the full chunk text for prompts.</summary>
public sealed record ChunkHit(SearchResultItem Item, string Content);

/// <summary>Search over the caller's documents. The user id parameter must come from the auth claim; results are always owner-filtered in SQL.</summary>
public interface ISearchService
{
    /// <summary>Search with results grouped into related documents.</summary>
    Task<SearchResponse> SearchAsync(string userId, SearchRequest request, CancellationToken ct);
    // Full chunk content for RAG prompts; same owner-filtered query as SearchAsync.
    /// <summary>Retrieves the top chunks for a query (vector, plus full-text fused with RRF when available).</summary>
    Task<IReadOnlyList<ChunkHit>> RetrieveAsync(string userId, string query, int top, double minScore, CancellationToken ct);
    /// <summary>Lists the caller's live documents plus shared ones.</summary>
    Task<IReadOnlyList<DocumentSummary>> ListDocumentsAsync(string userId, CancellationToken ct);
}

/// <summary>EF/SQL implementation of hybrid search (vector + optional full-text, fused with Reciprocal Rank Fusion).</summary>
public sealed class SearchService(
    ApplicationDbContext db,
    IEmbeddingService embeddings,
    IOptions<SearchOptions>? searchOptions = null,
    IReranker? reranker = null,
    ILogger<SearchService>? logger = null) : ISearchService
{
    /// <summary>Process-wide cache of whether the Chunks full-text index exists (null = not checked yet).</summary>
    private static bool? _fullTextAvailable;
    private readonly SearchOptions _opts = searchOptions?.Value ?? new SearchOptions { HybridEnabled = false };
    private const int SnippetLength = 400;

    /// <summary>Projection type for raw SQL results; property names match the query's column aliases.</summary>
    private sealed class Row
    {
        public long ChunkId { get; set; }
        public long DocumentId { get; set; }
        public string FileName { get; set; } = "";
        public string Path { get; set; } = "";
        public string? HeadingPath { get; set; }
        public int? PageNumber { get; set; }
        public string Content { get; set; } = "";
        public double Score { get; set; }
    }

    /// <summary>
    /// Embeds the query and runs the owner-filtered vector query (a larger candidate pool when hybrid). If hybrid is off, no full-text
    /// index exists, or the full-text query fails, returns the vector hits only; otherwise fuses both lists with RRF and optionally reranks.
    /// </summary>
    public async Task<IReadOnlyList<ChunkHit>> RetrieveAsync(string userId, string queryText, int top, double minScore, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(userId)) throw new ArgumentException("A user id is required.", nameof(userId));
        if (string.IsNullOrWhiteSpace(queryText)) return [];

        IReadOnlyList<ChunkHit> vectorHits;
        using (IngestionTelemetry.Stage("search.vector"))
        {
            var vector = (await embeddings.EmbedAsync([queryText], ct))[0];
            var query = SearchQueryBuilder.Build(userId, vector, _opts.HybridEnabled ? Math.Max(top, _opts.VectorTopK) : top, minScore);
            vectorHits = Map(await db.Database.SqlQueryRaw<Row>(query.Sql, query.Parameters).ToListAsync(ct), 0);
        }

        logger?.LogInformation("Vector search for {User}: {Count} candidates above {Min}; top scores [{Scores}]",
            userId.Trim().ToLowerInvariant(), vectorHits.Count, minScore, string.Join(", ", vectorHits.Take(5).Select(h => h.Item.Score.ToString("0.000"))));

        if (!_opts.HybridEnabled || !await HasFullTextAsync(ct))
            return vectorHits.Take(top).ToList();

        IReadOnlyList<ChunkHit> textHits;
        using (IngestionTelemetry.Stage("search.fulltext"))
        {
            try
            {
                var ft = SearchQueryBuilder.BuildFullText(userId, queryText, _opts.FullTextTopK);
                textHits = Map(await db.Database.SqlQueryRaw<Row>(ft.Sql, ft.Parameters).ToListAsync(ct), minScore);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger?.LogWarning(ex, "Full-text leg failed; using vector results only");
                return vectorHits.Take(top).ToList();
            }
        }

        logger?.LogInformation("Full-text leg returned {Count} candidates; fusing with {Vector} vector candidates (RRF)", textHits.Count, vectorHits.Count);
        // Full-text-only hits get the minimum score so they pass the RAG threshold; ranking comes from RRF.
        var byId = new Dictionary<long, ChunkHit>();
        foreach (var h in textHits) byId[h.Item.ChunkId] = h;
        foreach (var h in vectorHits) byId[h.Item.ChunkId] = h;
        var fused = RankFusion.Fuse([vectorHits.Select(h => h.Item.ChunkId).ToList(), textHits.Select(h => h.Item.ChunkId).ToList()], _opts.RrfK)
            .Select(f => byId[f.Id]).ToList();

        IReadOnlyList<ChunkHit> result = fused;
        if (_opts.RerankEnabled && reranker is not null) result = reranker.Rerank(queryText, fused);
        return result.Take(top).ToList();
    }

    /// <summary>Checks (and caches) whether a full-text index exists; on error returns false without caching so it is retried later.</summary>
    private async Task<bool> HasFullTextAsync(CancellationToken ct)
    {
        if (_fullTextAvailable is { } cached) return cached;
        try
        {
            var n = await db.Database.SqlQueryRaw<int>(SearchQueryBuilder.FullTextAvailableSql).ToListAsync(ct);
            _fullTextAvailable = n.FirstOrDefault() > 0;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger?.LogWarning(ex, "Could not determine full-text availability");
            return false;
        }
        return _fullTextAvailable.Value;
    }

    /// <summary>Converts rows to hits with a 400-char snippet; a positive <paramref name="scoreOverride"/> replaces the row score (used for full-text hits that have none).</summary>
    private static List<ChunkHit> Map(List<Row> rows, double scoreOverride) => rows.Select(r =>
        new ChunkHit(new SearchResultItem(r.ChunkId, r.DocumentId, r.FileName, r.Path, r.HeadingPath, r.PageNumber,
            r.Content.Length > SnippetLength ? r.Content[..SnippetLength] + "..." : r.Content, scoreOverride > 0 ? scoreOverride : r.Score),
            r.Content)).ToList();
    /// <inheritdoc />
    public async Task<SearchResponse> SearchAsync(string userId, SearchRequest request, CancellationToken ct)
    {
        var hits = await RetrieveAsync(userId, request.Query, request.Top, request.MinScore, ct);
        var results = hits.Select(h => h.Item).ToList();
        return new SearchResponse(results, SearchResults.RelatedDocuments(results));
    }
    /// <summary>Owner filter is applied in the database query (own + shared, not deleted), never after loading.</summary>
    public async Task<IReadOnlyList<DocumentSummary>> ListDocumentsAsync(string userId, CancellationToken ct)
    {
        var owner = userId.Trim().ToLowerInvariant();
        return await db.Documents.AsNoTracking()
            .Where(d => !d.IsDeleted && (d.OwnerId == owner || d.OwnerId == OwnerIds.Shared))
            .OrderBy(d => d.OwnerId).ThenBy(d => d.Path)
            .Select(d => new DocumentSummary(d.Id, d.OwnerId, d.Path, d.FileName, d.FileType, d.SizeBytes, d.Status.ToString(), d.IndexedAt))
            .ToListAsync(ct);
    }
}

/// <summary>Helpers for shaping search results.</summary>
public static class SearchResults
{
    /// <summary>Groups chunk results by document, keeping the best score, ordered best first.</summary>
    public static IReadOnlyList<RelatedDocument> RelatedDocuments(IEnumerable<SearchResultItem> results) =>
        results.GroupBy(r => r.DocumentId)
            .Select(g => new RelatedDocument(g.Key, g.First().FileName, g.First().Path, g.Max(x => x.Score)))
            .OrderByDescending(d => d.BestScore).ToList();
}

/// <summary>DI registration for search.</summary>
public static class SearchServiceCollectionExtensions
{
    /// <summary>Binds SearchOptions and registers the reranker (used only if RerankEnabled) and a scoped <see cref="ISearchService"/> (scoped because it uses the DbContext).</summary>
    public static IServiceCollection AddSearchServices(this IServiceCollection services)
    {
        services.AddOptions<SearchOptions>().BindConfiguration(SearchOptions.SectionName);
        services.AddSingleton<IReranker, TermOverlapReranker>();
        services.AddScoped<ISearchService, SearchService>();
        return services;
    }
}