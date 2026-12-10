namespace AiDocSearch.Data.Models.Entities;

/// <summary>Indexing state of a document.</summary>
public enum DocumentStatus { Pending = 0, Indexed = 1, Failed = 2 }

/// <summary>A source file under an owner's folder. Deleted files are soft-deleted (IsDeleted) rather than removed.</summary>
public class Document
{
    public long Id { get; set; }
    /// <summary>Lower-case folder name of the owner, or "_shared".</summary>
    public string OwnerId { get; set; } = "";
    /// <summary>Path relative to the owner's folder; unique together with OwnerId.</summary>
    public string Path { get; set; } = "";
    public string FileName { get; set; } = "";
    /// <summary>SHA-256 of the file bytes; a different value means the file changed and must be re-ingested.</summary>
    public string ContentHash { get; set; } = "";
    public string FileType { get; set; } = "";
    public long SizeBytes { get; set; }
    public DateTime LastModified { get; set; }
    public DocumentStatus Status { get; set; }
    public DateTime? IndexedAt { get; set; }
    /// <summary>Soft delete: set when the file disappears; the row is hidden from search and revived if the file returns.</summary>
    public bool IsDeleted { get; set; }
    public string? Metadata { get; set; }

    public List<Chunk> Chunks { get; set; } = [];
}
