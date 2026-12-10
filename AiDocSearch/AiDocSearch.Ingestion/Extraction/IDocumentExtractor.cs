namespace AiDocSearch.Ingestion.Extraction;

/// <summary>Converts one file type (by extension) into Markdown text.</summary>
public interface IDocumentExtractor
{
    /// <summary>Lower-case extensions including the dot (e.g. ".pdf") handled by this extractor.</summary>
    IReadOnlyCollection<string> SupportedExtensions { get; }

    // Returns the document content normalized to Markdown.
    Task<string> ExtractAsync(string filePath, CancellationToken cancellationToken);
}