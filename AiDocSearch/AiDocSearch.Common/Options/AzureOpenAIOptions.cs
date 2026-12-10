namespace AiDocSearch.Common.Options;

/// <summary>Azure OpenAI settings bound from the "AzureOpenAI" section; secrets are not stored here (managed identity by default).</summary>
public class AzureOpenAIOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "AzureOpenAI";
    /// <summary>Marker prefix of template values (e.g. REPLACE_ME_ENDPOINT) that means "not configured".</summary>
    public const string PlaceholderPrefix = "REPLACE_ME";

    /// <summary>Azure OpenAI resource endpoint URL.</summary>
    public string Endpoint { get; set; } = "";
    /// <summary>Embedding model deployment name.</summary>
    public string EmbeddingDeployment { get; set; } = "text-embedding-3-small";
    /// <summary>Chat model deployment name.</summary>
    public string ChatDeployment { get; set; } = "gpt-4o";
    // Optional. When empty, DefaultAzureCredential (az login / managed identity) is used.
    public string? ApiKey { get; set; }
    /// <summary>Embedding vector size; must match the <c>vector(1536)</c> column.</summary>
    public int EmbeddingDimensions { get; set; } = 1536;

    // True when Endpoint/ApiKey still hold template or dummy placeholder values.
    public bool IsPlaceholder =>
        string.IsNullOrWhiteSpace(Endpoint)
        || Endpoint.Contains('<')
        || Endpoint.Contains(PlaceholderPrefix, StringComparison.OrdinalIgnoreCase)
        || (ApiKey?.Contains(PlaceholderPrefix, StringComparison.OrdinalIgnoreCase) ?? false);
}
