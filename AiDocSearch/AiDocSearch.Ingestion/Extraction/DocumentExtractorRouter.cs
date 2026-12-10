namespace AiDocSearch.Ingestion.Extraction;

public sealed class DocumentExtractorRouter
{
    private readonly Dictionary<string, IDocumentExtractor> _byExtension = new(StringComparer.OrdinalIgnoreCase);

    public DocumentExtractorRouter(IEnumerable<IDocumentExtractor> extractors)
    {
        foreach (var extractor in extractors)
            foreach (var ext in extractor.SupportedExtensions)
                _byExtension[ext] = extractor;
    }

    public bool CanExtract(string filePath) => _byExtension.ContainsKey(Path.GetExtension(filePath));

    public Task<string> ExtractAsync(string filePath, CancellationToken cancellationToken)
    {
        var ext = Path.GetExtension(filePath);
        return _byExtension.TryGetValue(ext, out var extractor)
            ? extractor.ExtractAsync(filePath, cancellationToken)
            : throw new NotSupportedException($"No extractor registered for '{ext}'.");
    }
}
