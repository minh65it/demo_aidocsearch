namespace AiDocSearch.Data.Models.Entities;

/// <summary>Lifecycle of an ingestion job.</summary>
public enum IngestionJobStatus { Queued = 0, Running = 1, Succeeded = 2, Failed = 3, Skipped = 4 }

/// <summary>Record of one ingestion attempt for a document (status, attempts, error).</summary>
public class IngestionJob
{
    public long Id { get; set; }
    public long DocumentId { get; set; }
    public Document Document { get; set; } = null!;
    public IngestionJobStatus Status { get; set; }
    public int Attempts { get; set; }
    public string? Error { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
}
