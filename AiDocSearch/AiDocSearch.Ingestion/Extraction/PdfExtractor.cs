using System.Text;
using System.Text.RegularExpressions;
using AiDocSearch.Common.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace AiDocSearch.Ingestion.Extraction;

/// <summary>Plain text of one PDF page (1-based page number).</summary>
public sealed record PdfPageText(int PageNumber, string Text);

/// <summary>Markdown produced by layout analysis and the number of pages analyzed.</summary>
public sealed record LayoutResult(string Markdown, int PageCount);

// Document Intelligence abstraction so the PDF decision logic is testable without Azure.
/// <summary>Cloud PDF layout analysis (Azure AI Document Intelligence).</summary>
public interface IPdfLayoutAnalyzer
{
    /// <summary>False when no client is available (placeholder settings).</summary>
    bool IsConfigured { get; }
    /// <summary>Analyzes the PDF; <paramref name="contentHash"/> identifies the file bytes for caching.</summary>
    Task<LayoutResult> AnalyzeAsync(string filePath, string contentHash, CancellationToken cancellationToken);
}

/// <summary>Pure decision logic for when a PDF should be sent to Document Intelligence instead of using local text.</summary>
public static partial class PdfFallbackPolicy
{
    /// <summary>Detects runs of 2+ spaces or tabs between text, a cheap sign of column-aligned tables.</summary>
    [GeneratedRegex(@"\S( {2,}|\t)\S")]
    private static partial Regex ColumnGap();

    /// <summary>Heuristic: a page of at least 5 lines where over 40% of lines have 2+ column gaps is probably a table, which plain text extraction garbles.</summary>
    public static bool LooksTableLike(string pageText)
    {
        var lines = pageText.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length < 5) return false;
        var tabular = lines.Count(l => ColumnGap().Matches(l).Count >= 2);
        return tabular / (double)lines.Length > 0.4;
    }

    /// <summary>
    /// Never when the analyzer is unavailable or Mode is Never; always when Mode is Always or no local pages were read.
    /// In Auto mode, falls back when the share of "poor" pages (almost no text, i.e. scanned, or table-like) exceeds ComplexPageRatio.
    /// </summary>
    public static bool ShouldUseDocumentIntelligence(DocumentIntelligenceOptions options, bool analyzerConfigured, IReadOnlyList<PdfPageText> pages)
    {
        if (!analyzerConfigured || options.Mode == DocumentIntelligenceMode.Never) return false;
        if (options.Mode == DocumentIntelligenceMode.Always) return true;
        if (pages.Count == 0) return true;

        var poor = pages.Count(p => p.Text.Trim().Length < options.MinCharsPerPage || LooksTableLike(p.Text));
        return poor / (double)pages.Count > options.ComplexPageRatio;
    }
}

/// <summary>PDF extractor: reads text locally with PdfPig first and uses Document Intelligence per <see cref="PdfFallbackPolicy"/>.</summary>
public sealed class PdfExtractor(
    IOptions<DocumentIntelligenceOptions> options,
    IPdfLayoutAnalyzer? analyzer = null,
    ILogger<PdfExtractor>? logger = null) : IDocumentExtractor
{
    /// <inheritdoc />
    public IReadOnlyCollection<string> SupportedExtensions { get; } = [".pdf"];

    /// <summary>
    /// Skips local reading only in Always mode with a usable analyzer. A local read failure is deferred: if the fallback is chosen
    /// (e.g. empty pages) Document Intelligence still gets a chance, otherwise the local error is thrown.
    /// </summary>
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

    /// <summary>Reads each page's text in reading order using PdfPig.</summary>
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