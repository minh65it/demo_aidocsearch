namespace AiDocSearch.Common.Options;

public class AzureOpenAIOptions
{
    public const string SectionName = "AzureOpenAI";
    public const string PlaceholderPrefix = "REPLACE_ME";

    public string Endpoint { get; set; } = "";
    public string EmbeddingDeployment { get; set; } = "text-embedding-3-small";
    public string ChatDeployment { get; set; } = "gpt-4o";
    // Optional. When empty, DefaultAzureCredential (az login / managed identity) is used.
    public string? ApiKey { get; set; }
    public int EmbeddingDimensions { get; set; } = 1536;

    // True when Endpoint/ApiKey still hold template or dummy placeholder values.
    public bool IsPlaceholder =>
        string.IsNullOrWhiteSpace(Endpoint)
        || Endpoint.Contains('<')
        || Endpoint.Contains(PlaceholderPrefix, StringComparison.OrdinalIgnoreCase)
        || (ApiKey?.Contains(PlaceholderPrefix, StringComparison.OrdinalIgnoreCase) ?? false);
}
