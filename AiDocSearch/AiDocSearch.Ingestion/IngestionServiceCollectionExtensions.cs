using AiDocSearch.Ingestion.Chunking;
using AiDocSearch.Ingestion.Embeddings;
using AiDocSearch.Ingestion.Extraction;
using Microsoft.Extensions.DependencyInjection;

namespace AiDocSearch.Ingestion;

public static class IngestionServiceCollectionExtensions
{
    public static IServiceCollection AddIngestion(this IServiceCollection services)
    {
        services.AddSingleton<IDocumentExtractor, PlainTextExtractor>();
        services.AddSingleton<IDocumentExtractor, MarkdownExtractor>();
        services.AddSingleton<DocumentExtractorRouter>();
        services.AddSingleton<ITokenCounter, TiktokenTokenCounter>();
        services.AddSingleton<IChunker, MarkdownChunker>();
        services.AddEmbeddingService();
        return services;
    }
}