namespace AiDocSearch.Common.Search;

/// <summary>Search request; the user id is deliberately absent (taken from the auth claim). MinScore is a cosine-similarity cutoff.</summary>
public record SearchRequest(string Query, int Top = 10, double MinScore = 0.15);

/// <summary>One matching chunk with its location (document, heading path, page) and a display snippet.</summary>
public record SearchResultItem(
    long ChunkId,
    long DocumentId,
    string FileName,
    string Path,
    string? HeadingPath,
    int? PageNumber,
    string Snippet,
    double Score);

/// <summary>A document that has at least one matching chunk; BestScore is the highest chunk score.</summary>
public record RelatedDocument(long DocumentId, string FileName, string Path, double BestScore);

/// <summary>Chunk-level results plus the distinct documents they came from.</summary>
public record SearchResponse(
    IReadOnlyList<SearchResultItem> Results,
    IReadOnlyList<RelatedDocument> Documents);

/// <summary>Listing entry for a document visible to the caller; Status is the DocumentStatus name.</summary>
public record DocumentSummary(
    long Id,
    string OwnerId,
    string Path,
    string FileName,
    string FileType,
    long SizeBytes,
    string Status,
    DateTime? IndexedAt);
