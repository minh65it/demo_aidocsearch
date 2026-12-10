using AiDocSearch.Common;
using Microsoft.Data.SqlClient;
using Microsoft.Data.SqlTypes;

namespace AiDocSearch.Services.Search;

public sealed record SearchQuery(string Sql, SqlParameter[] Parameters);

// Builds the vector query. The owner filter is part of the SQL itself so rows of other users are never
// returned from the database, regardless of what is done with the results afterwards.
public static class SearchQueryBuilder
{
    public const string OwnerFilter = "c.OwnerId IN (@userId, @sharedId)";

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

    public const string FullTextAvailableSql =
        "SELECT CAST(COUNT(*) AS int) AS Value FROM sys.fulltext_indexes WHERE object_id = OBJECT_ID('dbo.Chunks')";}