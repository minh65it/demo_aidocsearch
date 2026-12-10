namespace AiDocSearch.Common.Options;

public class IngestionOptions
{
    public const string SectionName = "Ingestion";

    public string RootFolder { get; set; } = "";
    public int ScanIntervalSeconds { get; set; } = 60;
    public int ChunkMinTokens { get; set; } = 300;
    public int ChunkMaxTokens { get; set; } = 800;
    public int ChunkOverlapPercent { get; set; } = 12;
    public string SharedFolderName { get; set; } = "_shared";
    public int EmbeddingBatchSize { get; set; } = 16;
}
