using Microsoft.Data.SqlTypes;

namespace AiDocSearch.Data.Models.Entities;

public class Chunk
{
    public long Id { get; set; }
    public long DocumentId { get; set; }
    public Document Document { get; set; } = null!;
    public string OwnerId { get; set; } = "";
    public int ChunkIndex { get; set; }
    public string Content { get; set; } = "";
    public string? HeadingPath { get; set; }
    public int? PageNumber { get; set; }
    public int TokenCount { get; set; }
    public string ContentHash { get; set; } = "";
    public string? EmbeddingModel { get; set; }
    public SqlVector<float>? Embedding { get; set; }
    public string? Metadata { get; set; }
}
