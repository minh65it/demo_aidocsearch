using System.Text;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace AiDocSearch.Ingestion.Extraction;

public sealed class DocxExtractor : IDocumentExtractor
{
    public IReadOnlyCollection<string> SupportedExtensions { get; } = [".docx"];

    public Task<string> ExtractAsync(string filePath, CancellationToken cancellationToken)
    {
        using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return Task.FromResult(ExtractFromStream(stream));
    }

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

    private static string ParagraphText(Paragraph p) =>
        string.Concat(p.Descendants<Text>().Select(t => t.Text));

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

    private static int HeadingLevel(string style)
    {
        if (style.Equals("Title", StringComparison.OrdinalIgnoreCase)) return 1;
        if (style.StartsWith("Heading", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(style.AsSpan("Heading".Length), out var n) && n is >= 1 and <= 6)
            return n;
        return 0;
    }

    private static void AppendTable(StringBuilder sb, Table table)
    {
        var rows = table.Elements<TableRow>()
            .Select(r => r.Elements<TableCell>().Select(c => Cell(c)).ToList())
            .Where(r => r.Count > 0).ToList();
        if (rows.Count == 0) return;
        MarkdownTable.Append(sb, rows[0], rows.Skip(1));
        sb.Append('\n');
    }

    private static string Cell(TableCell c) =>
        string.Join(" ", c.Descendants<Paragraph>().Select(ParagraphText).Where(s => s.Length > 0));
}

public static class MarkdownTable
{
    public static string Escape(string s) => s.Replace("\r", " ").Replace("\n", " ").Replace("|", "\\|").Trim();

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