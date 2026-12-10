using AiDocSearch.Common.Options;
using AiDocSearch.Ingestion.Extraction;
using ClosedXML.Excel;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Microsoft.Extensions.Options;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace AiDocSearch.Ingestion.Tests;

/// <summary>Tests for the per-format document extractors and the PDF fallback router.</summary>
public sealed class ExtractorTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("extract").FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    private sealed class FakeAnalyzer(bool configured) : IPdfLayoutAnalyzer
    {
        public int Calls;
        public bool IsConfigured => configured;
        public Task<LayoutResult> AnalyzeAsync(string filePath, string contentHash, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(new LayoutResult("# From DI", 3));
        }
    }

    private string MakePdf(params string[] pageTexts)
    {
        var b = new PdfDocumentBuilder();
        var font = b.AddStandard14Font(Standard14Font.Helvetica);
        foreach (var text in pageTexts)
        {
            var page = b.AddPage(595, 842);
            if (text.Length > 0) page.AddText(text, 12, new PdfPoint(25, 800), font);
        }
        var path = Path.Combine(_dir, Guid.NewGuid() + ".pdf");
        File.WriteAllBytes(path, b.Build());
        return path;
    }

    private static IOptions<DocumentIntelligenceOptions> Opts(DocumentIntelligenceMode mode) =>
        Options.Create(new DocumentIntelligenceOptions { Mode = mode });

    [Fact]
    public async Task Docx_headings_lists_and_tables_become_markdown()
    {
        var path = Path.Combine(_dir, "a.docx");
        using (var doc = WordprocessingDocument.Create(path, WordprocessingDocumentType.Document))
        {
            var main = doc.AddMainDocumentPart();
            main.Document = new Document(new Body(
                new Paragraph(new ParagraphProperties(new ParagraphStyleId { Val = "Heading1" }), new Run(new Text("Intro"))),
                new Paragraph(new Run(new Text("Hello world"))),
                new Paragraph(new ParagraphProperties(new NumberingProperties(new NumberingLevelReference { Val = 0 }, new NumberingId { Val = 1 })), new Run(new Text("item one"))),
                new Table(
                    new TableRow(new TableCell(new Paragraph(new Run(new Text("Name")))), new TableCell(new Paragraph(new Run(new Text("Qty"))))),
                    new TableRow(new TableCell(new Paragraph(new Run(new Text("Apple")))), new TableCell(new Paragraph(new Run(new Text("3"))))))));
        }

        var md = await new DocxExtractor().ExtractAsync(path, default);

        Assert.Contains("# Intro", md);
        Assert.Contains("Hello world", md);
        Assert.Contains("- item one", md);
        Assert.Contains("| Name | Qty |", md);
        Assert.Contains("| Apple | 3 |", md);
    }

    [Fact]
    public async Task Xlsx_sheets_become_tables_with_repeated_header_and_cached_formula_values()
    {
        var path = Path.Combine(_dir, "a.xlsx");
        using (var wb = new XLWorkbook())
        {
            var ws = wb.AddWorksheet("Sales");
            ws.Cell(1, 1).Value = "Item"; ws.Cell(1, 2).Value = "Amount";
            for (var r = 2; r <= 101; r++) { ws.Cell(r, 1).Value = "row" + r; ws.Cell(r, 2).Value = r; }
            ws.Cell(102, 1).Value = "total"; ws.Cell(102, 2).FormulaA1 = "SUM(B2:B101)";
            wb.AddWorksheet("Empty");
            wb.SaveAs(path);
        }

        var md = await new XlsxExtractor().ExtractAsync(path, default);

        Assert.Contains("## Sales", md);
        Assert.DoesNotContain("## Empty", md);
        Assert.True(md.Split("| Item | Amount |").Length - 1 >= 3, "header repeats per block");
        Assert.Contains("| row2 | 2 |", md);
        Assert.Contains("| total | 5150 |", md);
    }

    [Fact]
    public async Task Pdf_local_extraction_uses_page_headings()
    {
        var text = new string('x', 10).Replace("x", "Hello ") + "this page has plenty of text to pass the local text-layer check.";
        var path = MakePdf(text);
        var analyzer = new FakeAnalyzer(true);

        var md = await new PdfExtractor(Opts(DocumentIntelligenceMode.Auto), analyzer).ExtractAsync(path, default);

        Assert.Contains("## Page 1", md);
        Assert.Contains("Hello", md);
        Assert.Equal(0, analyzer.Calls);
    }

    [Fact]
    public async Task Pdf_without_text_layer_falls_back_to_document_intelligence_in_auto_mode()
    {
        var path = MakePdf("");
        var analyzer = new FakeAnalyzer(true);

        var md = await new PdfExtractor(Opts(DocumentIntelligenceMode.Auto), analyzer).ExtractAsync(path, default);

        Assert.Equal("# From DI", md);
        Assert.Equal(1, analyzer.Calls);
    }

    [Fact]
    public async Task Pdf_never_mode_and_unconfigured_analyzer_skip_document_intelligence()
    {
        var path = MakePdf("");
        var never = new FakeAnalyzer(true);
        var unconfigured = new FakeAnalyzer(false);

        await new PdfExtractor(Opts(DocumentIntelligenceMode.Never), never).ExtractAsync(path, default);
        await new PdfExtractor(Opts(DocumentIntelligenceMode.Auto), unconfigured).ExtractAsync(path, default);
        await new PdfExtractor(Opts(DocumentIntelligenceMode.Auto), null).ExtractAsync(path, default);

        Assert.Equal(0, never.Calls);
        Assert.Equal(0, unconfigured.Calls);
    }

    [Fact]
    public async Task Pdf_always_mode_uses_document_intelligence()
    {
        var path = MakePdf("plenty of readable text " + new string('a', 100));
        var analyzer = new FakeAnalyzer(true);

        await new PdfExtractor(Opts(DocumentIntelligenceMode.Always), analyzer).ExtractAsync(path, default);

        Assert.Equal(1, analyzer.Calls);
    }

    [Fact]
    public void Table_like_pages_trigger_fallback_decision()
    {
        var table = string.Join('\n', Enumerable.Range(0, 10).Select(i => $"item{i}   qty{i}   price{i}   total{i}"));
        var opts = new DocumentIntelligenceOptions { Mode = DocumentIntelligenceMode.Auto };

        Assert.True(PdfFallbackPolicy.ShouldUseDocumentIntelligence(opts, true, [new PdfPageText(1, table)]));
        Assert.False(PdfFallbackPolicy.ShouldUseDocumentIntelligence(opts, true, [new PdfPageText(1, new string('a', 200))]));
    }

    [Fact]
    public void Placeholder_document_intelligence_options_are_detected()
    {
        Assert.True(new DocumentIntelligenceOptions { Endpoint = "https://REPLACE_ME_DUMMY_DOCINTEL.cognitiveservices.azure.com/" }.IsPlaceholder);
        Assert.True(new DocumentIntelligenceOptions { Endpoint = "" }.IsPlaceholder);
        Assert.False(new DocumentIntelligenceOptions { Endpoint = "https://real.cognitiveservices.azure.com/" }.IsPlaceholder);
    }

    [Fact]
    public void Router_picks_extractor_by_extension_case_insensitively()
    {
        var router = new DocumentExtractorRouter([new DocxExtractor(), new XlsxExtractor(), new PdfExtractor(Opts(DocumentIntelligenceMode.Never)), new MarkdownExtractor()]);

        Assert.True(router.CanExtract(@"C:\x\A.DOCX"));
        Assert.True(router.CanExtract("b.pdf"));
        Assert.True(router.CanExtract("c.xlsx"));
        Assert.False(router.CanExtract("d.exe"));
    }
}