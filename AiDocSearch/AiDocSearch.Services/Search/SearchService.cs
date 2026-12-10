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

public sealed record ChunkHit(SearchResultItem Item, string Content);

public interface ISearchService
{
    Task<SearchResponse> SearchAsync(string userId, SearchRequest request, CancellationToken ct);
    // Full chunk content for RAG prompts; same owner-filtered query as SearchAsync.
    Task<IReadOnlyList<ChunkHit>> RetrieveAsync(string userId, string query, int top, double minScore, CancellationToken ct);
    Task<IReadOnlyList<DocumentSummary>> ListDocumentsAsync(string userId, CancellationToken ct);
}

public sealed class SearchService(
    ApplicationDbContext db,
    IEmbeddingService embeddings,
    IOptions<SearchOptions>? searchOptions = null,
    IReranker? reranker = null,
    ILogger<SearchService>? logger = null) : ISearchService
{
    private static bool? _fullTextAvailable;
    private readonly SearchOptions _opts = searchOptions?.Value ?? new SearchOptions { HybridEnabled = false };
    private const int SnippetLength = 400;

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

    private static List<ChunkHit> Map(List<Row> rows, double scoreOverride) => rows.Select(r =>
        new ChunkHit(new SearchResultItem(r.ChunkId, r.DocumentId, r.FileName, r.Path, r.HeadingPath, r.PageNumber,
            r.Content.Length > SnippetLength ? r.Content[..SnippetLength] + "..." : r.Content, scoreOverride > 0 ? scoreOverride : r.Score),
            r.Content)).ToList();
    public async Task<SearchResponse> SearchAsync(string userId, SearchRequest request, CancellationToken ct)
    {
        var hits = await RetrieveAsync(userId, request.Query, request.Top, request.MinScore, ct);
        var results = hits.Select(h => h.Item).ToList();
        return new SearchResponse(results, SearchResults.RelatedDocuments(results));
    }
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

public static class SearchResults
{
    public static IReadOnlyList<RelatedDocument> RelatedDocuments(IEnumerable<SearchResultItem> results) =>
        results.GroupBy(r => r.DocumentId)
            .Select(g => new RelatedDocument(g.Key, g.First().FileName, g.First().Path, g.Max(x => x.Score)))
            .OrderByDescending(d => d.BestScore).ToList();
}

public static class SearchServiceCollectionExtensions
{
    public static IServiceCollection AddSearchServices(this IServiceCollection services)
    {
        services.AddOptions<SearchOptions>().BindConfiguration(SearchOptions.SectionName);
        services.AddSingleton<IReranker, TermOverlapReranker>();
        services.AddScoped<ISearchService, SearchService>();
        return services;
    }
}