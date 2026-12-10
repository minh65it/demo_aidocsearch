namespace AiDocSearch.Ingestion.Extraction;

public sealed class PlainTextExtractor : IDocumentExtractor
{
    public IReadOnlyCollection<string> SupportedExtensions { get; } = [".txt"];

    public async Task<string> ExtractAsync(string filePath, CancellationToken cancellationToken)
        => MarkdownNormalizer.Normalize(await ReadSharedAsync(filePath, cancellationToken));

    internal static async Task<string> ReadSharedAsync(string filePath, CancellationToken ct)
    {
        await using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream, detectEncodingFromByteOrderMarks: true);
        return await reader.ReadToEndAsync(ct);
    }
}

public sealed class MarkdownExtractor : IDocumentExtractor
{
    public IReadOnlyCollection<string> SupportedExtensions { get; } = [".md", ".markdown"];

    public async Task<string> ExtractAsync(string filePath, CancellationToken cancellationToken)
        => MarkdownNormalizer.Normalize(await PlainTextExtractor.ReadSharedAsync(filePath, cancellationToken));
}

public static class MarkdownNormalizer
{
    public static string Normalize(string text)
    {
        text = text.Replace("\r\n", "\n").Replace('\r', '\n').TrimStart('\uFEFF');
        return text.Trim();
    }
}
