using Microsoft.Data.SqlTypes;

namespace AiDocSearch.Data.Models.Entities;

/// <summary>A text chunk of a document with its embedding; the unit of retrieval and citation.</summary>
public class Chunk
{
    public long Id { get; set; }
    public long DocumentId { get; set; }
    public Document Document { get; set; } = null!;
    /// <summary>Denormalized from the document so the owner filter can run inside the vector/full-text SQL without a join.</summary>
    public string OwnerId { get; set; } = "";
    /// <summary>Zero-based position within the document.</summary>
    public int ChunkIndex { get; set; }
    public string Content { get; set; } = "";
    /// <summary>Heading trail (e.g. "A &gt; B") the chunk sits under; shown in citations.</summary>
    public string? HeadingPath { get; set; }
    /// <summary>Source page for paged formats (PDF), otherwise null.</summary>
    public int? PageNumber { get; set; }
    public int TokenCount { get; set; }
    /// <summary>Hash of content (plus heading path); lets re-ingestion reuse the existing embedding of an unchanged chunk.</summary>
    public string ContentHash { get; set; } = "";
    /// <summary>Embedding deployment used, so chunks can be re-embedded when the model changes.</summary>
    public string? EmbeddingModel { get; set; }
    /// <summary>Native SQL Server vector; null until embedded.</summary>
    public SqlVector<float>? Embedding { get; set; }
    public string? Metadata { get; set; }
}
