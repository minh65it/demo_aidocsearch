namespace AiDocSearch.Common.Options;

/// <summary>Ingestion pipeline settings ("Ingestion" section): where to read files and how to chunk/embed them.</summary>
public class IngestionOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "Ingestion";

    /// <summary>Root folder containing one subfolder per user (plus the shared folder).</summary>
    public string RootFolder { get; set; } = "";
    /// <summary>Interval of the periodic full scan.</summary>
    public int ScanIntervalSeconds { get; set; } = 60;
    /// <summary>A new heading section starts a new chunk only once the current chunk has at least this many tokens; smaller sections are merged.</summary>
    public int ChunkMinTokens { get; set; } = 300;
    /// <summary>Upper bound of chunk size in tokens (tables and code blocks are kept whole and may exceed it).</summary>
    public int ChunkMaxTokens { get; set; } = 800;
    /// <summary>Overlap budget as a percentage of ChunkMaxTokens: trailing whole blocks repeated at the start of the next chunk when a section is split by size.</summary>
    public int ChunkOverlapPercent { get; set; } = 12;
    /// <summary>Name of the folder whose documents belong to the shared owner (visible to everyone).</summary>
    public string SharedFolderName { get; set; } = "_shared";
    // FileSystemWatcher triggers a debounced rescan; the periodic scan still runs as a reconcile.
    public bool WatchEnabled { get; set; } = true;
    /// <summary>Quiet period after the last file event before a rescan, so bursts of writes cause a single scan.</summary>
    public int WatchDebounceSeconds { get; set; } = 3;
    /// <summary>Number of chunks sent per embedding request.</summary>
    public int EmbeddingBatchSize { get; set; } = 16;
}
