namespace AiDocSearch.Ingestion.Extraction;

public interface IDocumentExtractor
{
    IReadOnlyCollection<string> SupportedExtensions { get; }

    // Returns the document content normalized to Markdown.
    Task<string> ExtractAsync(string filePath, CancellationToken cancellationToken);
}