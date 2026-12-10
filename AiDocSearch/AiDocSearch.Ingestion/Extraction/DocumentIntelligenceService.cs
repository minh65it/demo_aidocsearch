using AiDocSearch.Common.Options;
using AiDocSearch.Ingestion.Telemetry;
using Azure;
using Azure.AI.DocumentIntelligence;
using Azure.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Polly;
using Polly.Retry;

namespace AiDocSearch.Ingestion.Extraction;

// Azure AI Document Intelligence (prebuilt-layout, Markdown output). Results are cached on disk by content hash
// so unchanged files are never analyzed (or billed) twice.
public sealed class DocumentIntelligenceService : IPdfLayoutAnalyzer
{
    private readonly DocumentIntelligenceOptions _options;
    private readonly ILogger<DocumentIntelligenceService> _logger;
    private readonly DocumentIntelligenceClient? _client;
    private readonly ResiliencePipeline _retry;
    private readonly string _cacheFolder;

    /// <summary>
    /// Builds the client when settings are real (key, else DefaultAzureCredential); with placeholders no client is created
    /// (<see cref="IsConfigured"/> false) and a warning explains that PDFs use local extraction only.
    /// </summary>
    public DocumentIntelligenceService(IOptions<DocumentIntelligenceOptions> options, ILogger<DocumentIntelligenceService> logger)
    {
        _options = options.Value;
        _logger = logger;
        _cacheFolder = string.IsNullOrWhiteSpace(_options.CacheFolder)
            ? Path.Combine(Path.GetTempPath(), "AiDocSearch", "di-cache")
            : _options.CacheFolder;

        if (_options.IsPlaceholder)
        {
            if (_options.Mode != DocumentIntelligenceMode.Never)
                _logger.LogWarning("DocumentIntelligence:Endpoint/ApiKey are empty or placeholders; Document Intelligence is skipped and PDFs use local extraction only.");
        }
        else
        {
            var endpoint = new Uri(_options.Endpoint);
            _client = string.IsNullOrWhiteSpace(_options.ApiKey)
                ? new DocumentIntelligenceClient(endpoint, new DefaultAzureCredential())
                : new DocumentIntelligenceClient(endpoint, new AzureKeyCredential(_options.ApiKey));
        }

        // Retries cover throttling (429) and transient failures with exponential backoff.
        _retry = new ResiliencePipelineBuilder()
            .AddRetry(new RetryStrategyOptions
            {
                MaxRetryAttempts = 5,
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true,
                Delay = TimeSpan.FromSeconds(2),
                ShouldHandle = new PredicateBuilder().Handle<RequestFailedException>(e => e.Status is 429 or >= 500 or 0)
            })
            .Build();
    }

    /// <inheritdoc />
    public bool IsConfigured => _client is not null;

    /// <summary>
    /// Returns Markdown and page count for the PDF. The disk cache is keyed by the file's content hash (with a sidecar .pages file),
    /// so unchanged files are never re-analyzed or re-billed; otherwise the file is analyzed with retries and the result cached.
    /// </summary>
    /// <param name="contentHash">SHA-256 of the file, used as the cache key.</param>
    public async Task<LayoutResult> AnalyzeAsync(string filePath, string contentHash, CancellationToken cancellationToken)
    {
        if (_client is null) throw new InvalidOperationException("Document Intelligence is not configured.");

        var cacheFile = Path.Combine(_cacheFolder, contentHash + ".md");
        var pagesFile = cacheFile + ".pages";
        if (File.Exists(cacheFile) && File.Exists(pagesFile) && int.TryParse(await File.ReadAllTextAsync(pagesFile, cancellationToken), out var cachedPages))
        {
            _logger.LogInformation("Document Intelligence cache hit for {File}", filePath);
            return new LayoutResult(await File.ReadAllTextAsync(cacheFile, cancellationToken), cachedPages);
        }

        byte[] bytes;
        await using (var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        using (var ms = new MemoryStream())
        {
            await stream.CopyToAsync(ms, cancellationToken);
            bytes = ms.ToArray();
        }

        using var scope = IngestionTelemetry.Stage("docintel.analyze");
        var result = await _retry.ExecuteAsync(async ct =>
        {
            var request = new AnalyzeDocumentOptions(_options.ModelId, BinaryData.FromBytes(bytes)) { OutputContentFormat = DocumentContentFormat.Markdown };
            var op = await _client.AnalyzeDocumentAsync(WaitUntil.Completed, request, ct);
            return op.Value;
        }, cancellationToken);

        var pageCount = result.Pages.Count;
        IngestionTelemetry.DocumentIntelligencePages.Add(pageCount);
        _logger.LogInformation("Document Intelligence analyzed {File}: {Pages} pages (billable)", filePath, pageCount);

        Directory.CreateDirectory(_cacheFolder);
        await File.WriteAllTextAsync(cacheFile, result.Content, cancellationToken);
        await File.WriteAllTextAsync(pagesFile, pageCount.ToString(), cancellationToken);
        return new LayoutResult(result.Content, pageCount);
    }
}