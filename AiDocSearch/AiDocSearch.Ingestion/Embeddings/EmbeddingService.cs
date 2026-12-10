using AiDocSearch.Common.Options;
using Azure;
using Azure.AI.OpenAI;
using Azure.Identity;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Polly;
using Polly.Retry;

namespace AiDocSearch.Ingestion.Embeddings;

/// <summary>Thrown when an AI call is attempted while Azure OpenAI settings are still placeholders; the API maps it to HTTP 503.</summary>
public class AzureOpenAINotConfiguredException() : InvalidOperationException(
    "Azure OpenAI is not configured: AzureOpenAI:Endpoint/ApiKey still contain placeholder values. " +
    "Set real values with `dotnet user-secrets set` (see README) or sign in with `az login` and set the endpoint.");

/// <summary>Creates embeddings for text.</summary>
public interface IEmbeddingService
{
    /// <summary>False when no generator exists (placeholder settings); callers skip embedding instead of failing.</summary>
    bool IsConfigured { get; }
    /// <summary>Embeds the texts and returns vectors in the same order. Throws <see cref="AzureOpenAINotConfiguredException"/> when not configured.</summary>
    Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken);
}

/// <summary>Batched, retried embedding calls through Microsoft.Extensions.AI.</summary>
public sealed class EmbeddingService : IEmbeddingService
{
    private readonly IEmbeddingGenerator<string, Embedding<float>>? _generator;
    private readonly AzureOpenAIOptions _ai;
    private readonly IngestionOptions _ingestion;
    private readonly ResiliencePipeline _retry;

    /// <summary>
    /// Creates the service; a null generator means "not configured". Retries use exponential backoff with jitter (5 attempts) but
    /// never retry configuration, cancellation or argument errors since those cannot succeed on retry.
    /// </summary>
    public EmbeddingService(
        IEmbeddingGenerator<string, Embedding<float>>? generator,
        IOptions<AzureOpenAIOptions> ai,
        IOptions<IngestionOptions> ingestion)
    {
        _generator = generator;
        _ai = ai.Value;
        _ingestion = ingestion.Value;
        _retry = new ResiliencePipelineBuilder()
            .AddRetry(new RetryStrategyOptions
            {
                MaxRetryAttempts = 5,
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true,
                Delay = TimeSpan.FromSeconds(1),
                ShouldHandle = new PredicateBuilder().Handle<Exception>(e => e is not (AzureOpenAINotConfiguredException or OperationCanceledException or ArgumentException))
            })
            .Build();
    }

    /// <inheritdoc />
    public bool IsConfigured => _generator is not null;

    /// <summary>Sends texts in batches of EmbeddingBatchSize, each batch wrapped in the retry pipeline; requests the configured dimensions.</summary>
    public async Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken)
    {
        if (_generator is null) throw new AzureOpenAINotConfiguredException();

        var results = new List<float[]>(texts.Count);
        var batchSize = Math.Max(1, _ingestion.EmbeddingBatchSize);
        var options = new EmbeddingGenerationOptions { Dimensions = _ai.EmbeddingDimensions };

        for (var i = 0; i < texts.Count; i += batchSize)
        {
            var batch = texts.Skip(i).Take(batchSize).ToList();
            var generated = await _retry.ExecuteAsync(
                async ct => await _generator.GenerateAsync(batch, options, ct), cancellationToken);
            results.AddRange(generated.Select(e => e.Vector.ToArray()));
        }
        return results;
    }
}

/// <summary>DI registration for embeddings.</summary>
public static class EmbeddingServiceCollectionExtensions
{
    // When Azure OpenAI settings are placeholders no client is created and IsConfigured is false,
    // so callers skip embedding instead of calling Azure.
    /// <summary>
    /// Registers <see cref="IEmbeddingService"/>. DI fallback policy: use an already-registered generator (e.g. a test fake) if any,
    /// else create an Azure one from options unless they are placeholders (then no generator).
    /// </summary>
    public static IServiceCollection AddEmbeddingService(this IServiceCollection services)
    {
        services.AddSingleton<IEmbeddingService>(sp =>
        {
            var ai = sp.GetRequiredService<IOptions<AzureOpenAIOptions>>();
            var existing = sp.GetService<IEmbeddingGenerator<string, Embedding<float>>>();
            var generator = existing ?? (ai.Value.IsPlaceholder ? null : CreateGenerator(ai.Value));
            return new EmbeddingService(generator, ai, sp.GetRequiredService<IOptions<IngestionOptions>>());
        });
        return services;
    }

    /// <summary>Builds an Azure OpenAI embedding generator: API key if supplied, otherwise DefaultAzureCredential (managed identity / az login).</summary>
    public static IEmbeddingGenerator<string, Embedding<float>> CreateGenerator(AzureOpenAIOptions o)
    {
        var endpoint = new Uri(o.Endpoint);
        var client = string.IsNullOrWhiteSpace(o.ApiKey)
            ? new AzureOpenAIClient(endpoint, new DefaultAzureCredential())
            : new AzureOpenAIClient(endpoint, new AzureKeyCredential(o.ApiKey));
        return client.GetEmbeddingClient(o.EmbeddingDeployment).AsIEmbeddingGenerator(o.EmbeddingDimensions);
    }
}