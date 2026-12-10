using AiDocSearch.Common;
using Microsoft.Data.SqlClient;
using Microsoft.Data.SqlTypes;

namespace AiDocSearch.Services.Search;

/// <summary>A parameterized SQL statement ready to run with SqlQueryRaw.</summary>
public sealed record SearchQuery(string Sql, SqlParameter[] Parameters);

// Builds the vector query. The owner filter is part of the SQL itself so rows of other users are never
// returned from the database, regardless of what is done with the results afterwards.
/// <summary>Builds the vector and full-text SQL; all user input goes through parameters.</summary>
public static class SearchQueryBuilder
{
    /// <summary>Per-user isolation predicate shared by both queries: the caller's own rows plus the shared owner.</summary>
    public const string OwnerFilter = "c.OwnerId IN (@userId, @sharedId)";

    /// <summary>
    /// Cosine-similarity vector search (score = 1 - cosine distance) over live documents only. The owner filter and min-score
    /// cutoff are in the WHERE clause; top is clamped to 1..100 and the user id is trimmed and lower-cased to match OwnerId.
    /// </summary>
    public static SearchQuery Build(string userId, float[] queryVector, int top, double minScore)
    {
        const string sql = $"""
            SELECT TOP (@top)
                c.Id AS ChunkId, c.DocumentId, d.FileName, d.Path, c.HeadingPath, c.PageNumber, c.Content,
                CAST(1.0 - VECTOR_DISTANCE('cosine', c.Embedding, @queryVector) AS float) AS Score
            FROM Chunks c
            INNER JOIN Documents d ON d.Id = c.DocumentId
            WHERE {OwnerFilter}
              AND d.IsDeleted = 0
              AND c.Embedding IS NOT NULL
              AND (1.0 - VECTOR_DISTANCE('cosine', c.Embedding, @queryVector)) >= @minScore
            ORDER BY VECTOR_DISTANCE('cosine', c.Embedding, @queryVector)
            """;

        return new SearchQuery(sql,
        [
            new SqlParameter("@top", Math.Clamp(top, 1, 100)),
            new SqlParameter("@userId", userId.Trim().ToLowerInvariant()),
            new SqlParameter("@sharedId", OwnerIds.Shared),
            new SqlParameter("@minScore", minScore),
            new SqlParameter("@queryVector", new SqlVector<float>(queryVector)),
        ]);
    }

    // Full-text leg. FREETEXTTABLE without top_n so the owner filter is applied to every match, then TOP by rank.
    /// <summary>Full-text search; Score is a placeholder 0 because ranking comes from the full-text RANK order and later RRF.</summary>
    public static SearchQuery BuildFullText(string userId, string queryText, int top)
    {
        const string sql = $"""
            SELECT TOP (@top)
                c.Id AS ChunkId, c.DocumentId, d.FileName, d.Path, c.HeadingPath, c.PageNumber, c.Content,
                CAST(0 AS float) AS Score
            FROM FREETEXTTABLE(Chunks, Content, @ftQuery) k
            INNER JOIN Chunks c ON c.Id = k.[KEY]
            INNER JOIN Documents d ON d.Id = c.DocumentId
            WHERE {OwnerFilter}
              AND d.IsDeleted = 0
            ORDER BY k.[RANK] DESC
            """;

        return new SearchQuery(sql,
        [
            new SqlParameter("@top", Math.Clamp(top, 1, 100)),
            new SqlParameter("@userId", userId.Trim().ToLowerInvariant()),
            new SqlParameter("@sharedId", OwnerIds.Shared),
            new SqlParameter("@ftQuery", queryText),
        ]);
    }

    /// <summary>Counts full-text indexes on Chunks; zero (e.g. LocalDB or not installed) triggers the vector-only fallback.</summary>
    public const string FullTextAvailableSql =
        "SELECT CAST(COUNT(*) AS int) AS Value FROM sys.fulltext_indexes WHERE object_id = OBJECT_ID('dbo.Chunks')";}