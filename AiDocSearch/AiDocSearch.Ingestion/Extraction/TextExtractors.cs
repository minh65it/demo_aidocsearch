namespace AiDocSearch.Ingestion.Extraction;

/// <summary>Extractor for .txt files.</summary>
public sealed class PlainTextExtractor : IDocumentExtractor
{
    /// <inheritdoc />
    public IReadOnlyCollection<string> SupportedExtensions { get; } = [".txt"];

    /// <inheritdoc />
    public async Task<string> ExtractAsync(string filePath, CancellationToken cancellationToken)
        => MarkdownNormalizer.Normalize(await ReadSharedAsync(filePath, cancellationToken));

    /// <summary>Reads text (BOM-detected encoding) with shared access so files open in another program can still be ingested.</summary>
    internal static async Task<string> ReadSharedAsync(string filePath, CancellationToken ct)
    {
        await using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream, detectEncodingFromByteOrderMarks: true);
        return await reader.ReadToEndAsync(ct);
    }
}

/// <summary>Extractor for Markdown files; content is already Markdown so it is only normalized.</summary>
public sealed class MarkdownExtractor : IDocumentExtractor
{
    /// <inheritdoc />
    public IReadOnlyCollection<string> SupportedExtensions { get; } = [".md", ".markdown"];

    /// <inheritdoc />
    public async Task<string> ExtractAsync(string filePath, CancellationToken cancellationToken)
        => MarkdownNormalizer.Normalize(await PlainTextExtractor.ReadSharedAsync(filePath, cancellationToken));
}

/// <summary>Whitespace normalization shared by all extractors.</summary>
public static class MarkdownNormalizer
{
    /// <summary>Converts CR/CRLF to LF, strips a BOM and trims the ends so identical content hashes identically regardless of platform.</summary>
    public static string Normalize(string text)
    {
        text = text.Replace("\r\n", "\n").Replace('\r', '\n').TrimStart('\uFEFF');
        return text.Trim();
    }
}
