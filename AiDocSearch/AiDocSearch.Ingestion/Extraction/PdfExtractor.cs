using System.Text;
using System.Text.RegularExpressions;
using AiDocSearch.Common.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace AiDocSearch.Ingestion.Extraction;

public sealed record PdfPageText(int PageNumber, string Text);

public sealed record LayoutResult(string Markdown, int PageCount);

// Document Intelligence abstraction so the PDF decision logic is testable without Azure.
public interface IPdfLayoutAnalyzer
{
    bool IsConfigured { get; }
    Task<LayoutResult> AnalyzeAsync(string filePath, string contentHash, CancellationToken cancellationToken);
}

public static partial class PdfFallbackPolicy
{
    [GeneratedRegex(@"\S( {2,}|\t)\S")]
    private static partial Regex ColumnGap();

    public static bool LooksTableLike(string pageText)
    {
        var lines = pageText.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length < 5) return false;
        var tabular = lines.Count(l => ColumnGap().Matches(l).Count >= 2);
        return tabular / (double)lines.Length > 0.4;
    }

    public static bool ShouldUseDocumentIntelligence(DocumentIntelligenceOptions options, bool analyzerConfigured, IReadOnlyList<PdfPageText> pages)
    {
        if (!analyzerConfigured || options.Mode == DocumentIntelligenceMode.Never) return false;
        if (options.Mode == DocumentIntelligenceMode.Always) return true;
        if (pages.Count == 0) return true;

        var poor = pages.Count(p => p.Text.Trim().Length < options.MinCharsPerPage || LooksTableLike(p.Text));
        return poor / (double)pages.Count > options.ComplexPageRatio;
    }
}

public sealed class PdfExtractor(
    IOptions<DocumentIntelligenceOptions> options,
    IPdfLayoutAnalyzer? analyzer = null,
    ILogger<PdfExtractor>? logger = null) : IDocumentExtractor
{
    public IReadOnlyCollection<string> SupportedExtensions { get; } = [".pdf"];

    public async Task<string> ExtractAsync(string filePath, CancellationToken cancellationToken)
    {
        var opts = options.Value;
        var diAvailable = analyzer is { IsConfigured: true };
        if (opts.Mode != DocumentIntelligenceMode.Never && !diAvailable)
            logger?.LogDebug("Document Intelligence is not configured (placeholder or missing); using local PDF extraction only.");

        IReadOnlyList<PdfPageText> pages = [];
        string? localError = null;
        if (opts.Mode != DocumentIntelligenceMode.Always || !diAvailable)
        {
            try { pages = ReadPages(filePath); }
            catch (Exception ex) when (ex is not OperationCanceledException) { localError = ex.Message; }
        }

        if (PdfFallbackPolicy.ShouldUseDocumentIntelligence(opts, diAvailable, pages))
        {
            var hash = await Hashing.Sha256HexOfFileAsync(filePath, cancellationToken);
            var result = await analyzer!.AnalyzeAsync(filePath, hash, cancellationToken);
            return MarkdownNormalizer.Normalize(result.Markdown);
        }

        if (localError is not null) throw new InvalidOperationException($"PDF could not be read: {localError}");
        return ToMarkdown(pages);
    }

    public static IReadOnlyList<PdfPageText> ReadPages(string filePath)
    {
        using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var pdf = PdfDocument.Open(stream);
        return pdf.GetPages().Select(p => new PdfPageText(p.Number, ContentOrderTextExtractor.GetText(p))).ToList();
    }

    // Each page becomes a "Page N" section so chunks carry the page in their heading path.
    public static string ToMarkdown(IReadOnlyList<PdfPageText> pages)
    {
        var sb = new StringBuilder();
        foreach (var page in pages)
        {
            var text = page.Text.Replace("\r\n", "\n").Trim();
            if (text.Length == 0) continue;
            sb.Append("## Page ").Append(page.PageNumber).Append("\n\n").Append(text).Append("\n\n");
        }
        return MarkdownNormalizer.Normalize(sb.ToString());
    }
}