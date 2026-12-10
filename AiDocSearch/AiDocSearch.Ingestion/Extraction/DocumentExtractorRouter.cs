namespace AiDocSearch.Ingestion.Extraction;

/// <summary>Chooses the <see cref="IDocumentExtractor"/> for a file by its (case-insensitive) extension.</summary>
public sealed class DocumentExtractorRouter
{
    private readonly Dictionary<string, IDocumentExtractor> _byExtension = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Indexes extractors by supported extension; if two claim the same extension the later registration wins.</summary>
    public DocumentExtractorRouter(IEnumerable<IDocumentExtractor> extractors)
    {
        foreach (var extractor in extractors)
            foreach (var ext in extractor.SupportedExtensions)
                _byExtension[ext] = extractor;
    }

    /// <summary>True if an extractor is registered for the file's extension.</summary>
    public bool CanExtract(string filePath) => _byExtension.ContainsKey(Path.GetExtension(filePath));

    /// <summary>Extracts Markdown using the matching extractor; throws <see cref="NotSupportedException"/> for unknown extensions.</summary>
    public Task<string> ExtractAsync(string filePath, CancellationToken cancellationToken)
    {
        var ext = Path.GetExtension(filePath);
        return _byExtension.TryGetValue(ext, out var extractor)
            ? extractor.ExtractAsync(filePath, cancellationToken)
            : throw new NotSupportedException($"No extractor registered for '{ext}'.");
    }
}
