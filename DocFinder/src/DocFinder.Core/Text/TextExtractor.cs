using ClosedXML.Excel;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using UglyToad.PdfPig;

namespace DocFinder.Core.Text;

/// <summary>Turns PDF, DOCX and XLSX files into plain text.</summary>
public static class TextExtractor
{
    public static string Extract(string path)
    {
        return Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".pdf" => ExtractPdf(path),
            ".docx" => ExtractDocx(path),
            ".xlsx" => ExtractXlsx(path),
            _ => throw new NotSupportedException($"Unsupported file type: {path}")
        };
    }

    private static string ExtractPdf(string path)
    {
        // Scanned PDFs have no text layer and will return empty. Add OCR for those (see README).
        using var pdf = PdfDocument.Open(path);
        var sb = new StringBuilder();
        foreach (var page in pdf.GetPages())
        {
            sb.AppendLine(page.Text);
        }
        return sb.ToString();
    }

    private static string ExtractDocx(string path)
    {
        using var doc = WordprocessingDocument.Open(path, isEditable: false);
        var body = doc.MainDocumentPart?.Document.Body;
        if (body is null) return string.Empty;

        // Paragraph-level extraction keeps line breaks, which the chunker relies on.
        return string.Join("\n", body.Descendants<Paragraph>().Select(p => p.InnerText));
    }

    private static string ExtractXlsx(string path)
    {
        using var workbook = new XLWorkbook(path);
        var sb = new StringBuilder();
        foreach (var ws in workbook.Worksheets)
        {
            sb.AppendLine($"Sheet: {ws.Name}");
            foreach (var row in ws.RowsUsed())
            {
                var cells = row.CellsUsed().Select(c => c.GetFormattedString());
                sb.AppendLine(string.Join(" | ", cells));
            }
        }
        return sb.ToString();
    }
}
