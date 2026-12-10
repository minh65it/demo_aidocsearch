namespace AiDocSearch.Common.Options;

/// <summary>When PDFs are sent to Azure AI Document Intelligence instead of being read locally.</summary>
public enum DocumentIntelligenceMode
{
    /// <summary>Always extract locally with PdfPig.</summary>
    Never,
    // Use Document Intelligence only when the local PDF text layer is missing/poor or the layout looks complex.
    /// <summary>Local first; fall back to Document Intelligence for scanned or complex PDFs.</summary>
    Auto,
    /// <summary>Always use Document Intelligence.</summary>
    Always
}

/// <summary>Settings for the optional Azure AI Document Intelligence PDF fallback ("DocumentIntelligence" section).</summary>
public class DocumentIntelligenceOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "DocumentIntelligence";

    /// <summary>Document Intelligence endpoint URL.</summary>
    public string Endpoint { get; set; } = "";
    // Optional. When empty, DefaultAzureCredential is used.
    public string? ApiKey { get; set; }
    /// <summary>Fallback policy for PDFs.</summary>
    public DocumentIntelligenceMode Mode { get; set; } = DocumentIntelligenceMode.Auto;
    /// <summary>Analysis model; prebuilt-layout returns structure (headings, tables) usable as Markdown.</summary>
    public string ModelId { get; set; } = "prebuilt-layout";
    // Auto mode: a page with fewer extracted characters than this counts as scanned/empty.
    public int MinCharsPerPage { get; set; } = 50;
    // Auto mode: fraction of pages that may be scanned/empty/table-heavy before falling back.
    public double ComplexPageRatio { get; set; } = 0.3;
    // Folder for cached DI results keyed by file content hash. Empty = temp folder.
    public string? CacheFolder { get; set; }

    /// <summary>True when Endpoint/ApiKey are empty or still template (REPLACE_ME_*) values, i.e. the service is effectively not configured.</summary>
    public bool IsPlaceholder =>
        string.IsNullOrWhiteSpace(Endpoint)
        || Endpoint.Contains('<')
        || Endpoint.Contains(AzureOpenAIOptions.PlaceholderPrefix, StringComparison.OrdinalIgnoreCase)
        || (ApiKey?.Contains(AzureOpenAIOptions.PlaceholderPrefix, StringComparison.OrdinalIgnoreCase) ?? false);
}