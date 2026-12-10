namespace AiDocSearch.Common.Options;

public enum DocumentIntelligenceMode
{
    Never,
    // Use Document Intelligence only when the local PDF text layer is missing/poor or the layout looks complex.
    Auto,
    Always
}

public class DocumentIntelligenceOptions
{
    public const string SectionName = "DocumentIntelligence";

    public string Endpoint { get; set; } = "";
    // Optional. When empty, DefaultAzureCredential is used.
    public string? ApiKey { get; set; }
    public DocumentIntelligenceMode Mode { get; set; } = DocumentIntelligenceMode.Auto;
    public string ModelId { get; set; } = "prebuilt-layout";
    // Auto mode: a page with fewer extracted characters than this counts as scanned/empty.
    public int MinCharsPerPage { get; set; } = 50;
    // Auto mode: fraction of pages that may be scanned/empty/table-heavy before falling back.
    public double ComplexPageRatio { get; set; } = 0.3;
    // Folder for cached DI results keyed by file content hash. Empty = temp folder.
    public string? CacheFolder { get; set; }

    public bool IsPlaceholder =>
        string.IsNullOrWhiteSpace(Endpoint)
        || Endpoint.Contains('<')
        || Endpoint.Contains(AzureOpenAIOptions.PlaceholderPrefix, StringComparison.OrdinalIgnoreCase)
        || (ApiKey?.Contains(AzureOpenAIOptions.PlaceholderPrefix, StringComparison.OrdinalIgnoreCase) ?? false);
}