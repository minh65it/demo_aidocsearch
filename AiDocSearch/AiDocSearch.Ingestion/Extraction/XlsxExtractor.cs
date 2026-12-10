using System.Text;
using ClosedXML.Excel;

namespace AiDocSearch.Ingestion.Extraction;

/// <summary>Extracts .xlsx to Markdown: one section per worksheet, tables split into row blocks so chunks stay small.</summary>
public sealed class XlsxExtractor : IDocumentExtractor
{
    /// <summary>Data rows per Markdown table block; each block repeats the header so every chunk is self-describing.</summary>
    public const int RowsPerBlock = 40;

    /// <inheritdoc />
    public IReadOnlyCollection<string> SupportedExtensions { get; } = [".xlsx"];

    /// <inheritdoc />
    public Task<string> ExtractAsync(string filePath, CancellationToken cancellationToken)
    {
        using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return Task.FromResult(ExtractFromStream(stream));
    }

    /// <summary>Converts a workbook stream to Markdown. Fully blank rows and sheets are dropped; a blank header row becomes "Column N".</summary>
    // One "## Sheet" section per worksheet; rows as Markdown tables in blocks with the header row repeated.
    public static string ExtractFromStream(Stream stream)
    {
        using var wb = new XLWorkbook(stream);
        var sb = new StringBuilder();
        foreach (var ws in wb.Worksheets)
        {
            var range = ws.RangeUsed();
            if (range is null) continue;

            var rows = range.Rows().Select(r => r.Cells().Select(CellText).ToList()).ToList();
            rows.RemoveAll(r => r.All(string.IsNullOrWhiteSpace));
            if (rows.Count == 0) continue;

            sb.Append("## ").Append(ws.Name).Append("\n\n");
            var header = rows[0];
            if (header.All(string.IsNullOrWhiteSpace))
                header = header.Select((_, i) => $"Column {i + 1}").ToList();
            var data = rows.Skip(1).ToList();
            if (data.Count == 0) data = [];

            if (data.Count == 0)
            {
                MarkdownTable.Append(sb, header, []);
                sb.Append('\n');
                continue;
            }
            foreach (var block in data.Chunk(RowsPerBlock))
            {
                MarkdownTable.Append(sb, header, block);
                sb.Append('\n');
            }
        }
        return MarkdownNormalizer.Normalize(sb.ToString());
    }

    /// <summary>Display text of a cell (formula cells use their cached value when present).</summary>
    // Formula cells use the cached value stored in the file; no recalculation.
    private static string CellText(IXLCell cell)
    {
        if (cell.HasFormula)
        {
            var cached = cell.CachedValue;
            if (!cached.IsBlank) return cached.ToString() ?? "";
        }
        return cell.GetFormattedString();
    }
}