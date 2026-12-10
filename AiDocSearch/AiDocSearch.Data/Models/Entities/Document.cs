namespace AiDocSearch.Data.Models.Entities;

public enum DocumentStatus { Pending = 0, Indexed = 1, Failed = 2 }

public class Document
{
    public long Id { get; set; }
    public string OwnerId { get; set; } = "";
    public string Path { get; set; } = "";
    public string FileName { get; set; } = "";
    public string ContentHash { get; set; } = "";
    public string FileType { get; set; } = "";
    public long SizeBytes { get; set; }
    public DateTime LastModified { get; set; }
    public DocumentStatus Status { get; set; }
    public DateTime? IndexedAt { get; set; }
    public bool IsDeleted { get; set; }
    public string? Metadata { get; set; }

    public List<Chunk> Chunks { get; set; } = [];
}
