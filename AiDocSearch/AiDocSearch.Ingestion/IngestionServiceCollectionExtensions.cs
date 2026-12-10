using AiDocSearch.Ingestion.Chunking;
using AiDocSearch.Ingestion.Embeddings;
using AiDocSearch.Ingestion.Extraction;
using Microsoft.Extensions.DependencyInjection;

namespace AiDocSearch.Ingestion;

/// <summary>DI registration for the ingestion pipeline.</summary>
public static class IngestionServiceCollectionExtensions
{
    /// <summary>
    /// Registers all extractors (the router picks by file extension), the PDF layout analyzer, token counter, chunker and embedding service.
    /// PdfExtractor is registered after the analyzer it depends on.
    /// </summary>
    public static IServiceCollection AddIngestion(this IServiceCollection services)
    {
        services.AddSingleton<IDocumentExtractor, PlainTextExtractor>();
        services.AddSingleton<IDocumentExtractor, MarkdownExtractor>();
        services.AddSingleton<IDocumentExtractor, DocxExtractor>();
        services.AddSingleton<IDocumentExtractor, XlsxExtractor>();
        services.AddSingleton<IPdfLayoutAnalyzer, DocumentIntelligenceService>();
        services.AddSingleton<IDocumentExtractor, PdfExtractor>();
        services.AddSingleton<DocumentExtractorRouter>();
        services.AddSingleton<ITokenCounter, TiktokenTokenCounter>();
        services.AddSingleton<IChunker, MarkdownChunker>();
        services.AddEmbeddingService();
        return services;
    }
}