namespace AiDocSearch.Common.Search;

public record SearchRequest(string Query, int Top = 10, double MinScore = 0.3);

public record SearchResultItem(
    long ChunkId,
    long DocumentId,
    string FileName,
    string Path,
    string? HeadingPath,
    int? PageNumber,
    string Snippet,
    double Score);

public record RelatedDocument(long DocumentId, string FileName, string Path, double BestScore);

public record SearchResponse(
    IReadOnlyList<SearchResultItem> Results,
    IReadOnlyList<RelatedDocument> Documents);

public record DocumentSummary(
    long Id,
    string OwnerId,
    string Path,
    string FileName,
    string FileType,
    long SizeBytes,
    string Status,
    DateTime? IndexedAt);
