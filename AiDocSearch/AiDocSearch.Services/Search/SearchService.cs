using AiDocSearch.Common;
using AiDocSearch.Common.Search;
using AiDocSearch.Data;
using AiDocSearch.Ingestion.Embeddings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AiDocSearch.Services.Search;

public interface ISearchService
{
    Task<SearchResponse> SearchAsync(string userId, SearchRequest request, CancellationToken ct);
    Task<IReadOnlyList<DocumentSummary>> ListDocumentsAsync(string userId, CancellationToken ct);
}

public sealed class SearchService(ApplicationDbContext db, IEmbeddingService embeddings) : ISearchService
{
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

    public async Task<SearchResponse> SearchAsync(string userId, SearchRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(userId)) throw new ArgumentException("A user id is required.", nameof(userId));
        if (string.IsNullOrWhiteSpace(request.Query)) return new SearchResponse([], []);

        var vector = (await embeddings.EmbedAsync([request.Query], ct))[0];
        var query = SearchQueryBuilder.Build(userId, vector, request.Top, request.MinScore);

        var rows = await db.Database.SqlQueryRaw<Row>(query.Sql, query.Parameters).ToListAsync(ct);

        var results = rows.Select(r => new SearchResultItem(
            r.ChunkId, r.DocumentId, r.FileName, r.Path, r.HeadingPath, r.PageNumber,
            r.Content.Length > SnippetLength ? r.Content[..SnippetLength] + "…" : r.Content, r.Score)).ToList();

        var documents = results.GroupBy(r => r.DocumentId)
            .Select(g => new RelatedDocument(g.Key, g.First().FileName, g.First().Path, g.Max(x => x.Score)))
            .OrderByDescending(d => d.BestScore).ToList();

        return new SearchResponse(results, documents);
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

public static class SearchServiceCollectionExtensions
{
    public static IServiceCollection AddSearchServices(this IServiceCollection services)
    {
        services.AddScoped<ISearchService, SearchService>();
        return services;
    }
}