using System.Text;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace AiDocSearch.Ingestion.Extraction;

/// <summary>Extracts .docx to Markdown: Title/Heading N styles become headings, list paragraphs become bullets, tables become Markdown tables.</summary>
public sealed class DocxExtractor : IDocumentExtractor
{
    /// <inheritdoc />
    public IReadOnlyCollection<string> SupportedExtensions { get; } = [".docx"];

    /// <inheritdoc />
    public Task<string> ExtractAsync(string filePath, CancellationToken cancellationToken)
    {
        using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return Task.FromResult(ExtractFromStream(stream));
    }

    /// <summary>Converts a docx stream to normalized Markdown, walking body paragraphs and tables in document order.</summary>
    public static string ExtractFromStream(Stream stream)
    {
        using var doc = WordprocessingDocument.Open(stream, false);
        var body = doc.MainDocumentPart?.Document?.Body;
        if (body is null) return "";

        var sb = new StringBuilder();
        foreach (var element in body.ChildElements)
        {
            switch (element)
            {
                case Paragraph p: AppendParagraph(sb, p); break;
                case Table t: AppendTable(sb, t); break;
            }
        }
        return MarkdownNormalizer.Normalize(sb.ToString());
    }

    /// <summary>Concatenated text runs of a paragraph.</summary>
    private static string ParagraphText(Paragraph p) =>
        string.Concat(p.Descendants<Text>().Select(t => t.Text));

    /// <summary>Appends a paragraph as a heading, an indented bullet (numbering level controls indent) or plain text; empty paragraphs are skipped.</summary>
    private static void AppendParagraph(StringBuilder sb, Paragraph p)
    {
        var text = ParagraphText(p).Trim();
        if (text.Length == 0) return;

        var style = p.ParagraphProperties?.ParagraphStyleId?.Val?.Value ?? "";
        var level = HeadingLevel(style);
        if (level > 0)
        {
            sb.Append('\n').Append('#', level).Append(' ').Append(text).Append("\n\n");
            return;
        }

        var numbering = p.ParagraphProperties?.NumberingProperties;
        if (numbering is not null || style.StartsWith("List", StringComparison.OrdinalIgnoreCase))
        {
            var ilvl = numbering?.NumberingLevelReference?.Val?.Value ?? 0;
            sb.Append(' ', ilvl * 2).Append("- ").Append(text).Append('\n');
            return;
        }

        sb.Append(text).Append("\n\n");
    }

    /// <summary>Maps a paragraph style id to a heading level (Title = 1, Heading1..6), or 0 for non-headings.</summary>
    private static int HeadingLevel(string style)
    {
        if (style.Equals("Title", StringComparison.OrdinalIgnoreCase)) return 1;
        if (style.StartsWith("Heading", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(style.AsSpan("Heading".Length), out var n) && n is >= 1 and <= 6)
            return n;
        return 0;
    }

    /// <summary>Appends a table as one Markdown table, treating the first row as the header; the table stays a single block for the chunker.</summary>
    private static void AppendTable(StringBuilder sb, Table table)
    {
        var rows = table.Elements<TableRow>()
            .Select(r => r.Elements<TableCell>().Select(c => Cell(c)).ToList())
            .Where(r => r.Count > 0).ToList();
        if (rows.Count == 0) return;
        MarkdownTable.Append(sb, rows[0], rows.Skip(1));
        sb.Append('\n');
    }

    /// <summary>Cell text: its paragraphs joined by spaces.</summary>
    private static string Cell(TableCell c) =>
        string.Join(" ", c.Descendants<Paragraph>().Select(ParagraphText).Where(s => s.Length > 0));
}

/// <summary>Shared Markdown pipe-table writer used by the docx and xlsx extractors.</summary>
public static class MarkdownTable
{
    /// <summary>Makes a cell safe for a single table row: flattens line breaks and escapes pipes.</summary>
    public static string Escape(string s) => s.Replace("\r", " ").Replace("\n", " ").Replace("|", "\\|").Trim();

    /// <summary>Writes header, separator and rows; rows are padded or truncated to the header width so the table stays rectangular.</summary>
    public static void Append(StringBuilder sb, IReadOnlyList<string> header, IEnumerable<IReadOnlyList<string>> rows)
    {
        var width = header.Count;
        sb.Append("| ").Append(string.Join(" | ", header.Select(Escape))).Append(" |\n");
        sb.Append("|").Append(string.Concat(Enumerable.Repeat(" --- |", width))).Append('\n');
        foreach (var row in rows)
        {
            var cells = row.Select(Escape).Concat(Enumerable.Repeat("", Math.Max(0, width - row.Count))).Take(width);
            sb.Append("| ").Append(string.Join(" | ", cells)).Append(" |\n");
        }
    }
}