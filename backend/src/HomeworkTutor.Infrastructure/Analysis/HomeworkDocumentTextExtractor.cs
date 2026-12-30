using System.Text;
using NPOI.HSSF.UserModel;
using NPOI.SS.UserModel;
using NPOI.XSSF.UserModel;
using NPOI.XWPF.UserModel;
using UglyToad.PdfPig;

namespace HomeworkTutor.Infrastructure.Analysis;

public sealed record HomeworkDocumentText(string FileName, string Kind, string Text);

public sealed record HomeworkMaterialSet(
    IReadOnlyList<LocalImagePayload> Images,
    IReadOnlyList<HomeworkDocumentText> Documents)
{
    public int TotalFileCount => Images.Count + Documents.Count;
}

internal static class HomeworkDocumentTextExtractor
{
    private const int MaxCharsPerFile = 20000;

    public static string Extract(string fullPath, string extension)
    {
        var text = extension.ToLowerInvariant() switch
        {
            ".pdf" => ExtractPdf(fullPath),
            ".docx" => ExtractDocx(fullPath),
            ".doc" => throw new InvalidOperationException("暂不支持旧版 .doc，请在 Word 中另存为 .docx 后重新上传"),
            ".xlsx" => ExtractXlsx(fullPath),
            ".xls" => ExtractXls(fullPath),
            ".txt" => File.ReadAllText(fullPath),
            _ => throw new InvalidOperationException($"暂不支持抽取该格式: {extension}")
        };

        text = Normalize(text);
        if (string.IsNullOrWhiteSpace(text))
            throw new InvalidOperationException($"未能从文件中抽取到文本: {Path.GetFileName(fullPath)}");

        return text.Length <= MaxCharsPerFile
            ? text
            : text[..MaxCharsPerFile] + "\n…(文本已截断)";
    }

    private static string ExtractPdf(string path)
    {
        var sb = new StringBuilder();
        using var document = PdfDocument.Open(path);
        foreach (var page in document.GetPages())
        {
            sb.AppendLine(page.Text);
            sb.AppendLine();
        }
        return sb.ToString();
    }

    private static string ExtractDocx(string path)
    {
        using var stream = File.OpenRead(path);
        using var doc = new XWPFDocument(stream);
        var sb = new StringBuilder();
        foreach (var paragraph in doc.Paragraphs)
            sb.AppendLine(paragraph.Text);

        foreach (var table in doc.Tables)
        {
            foreach (var row in table.Rows)
            {
                var cells = row.GetTableCells().Select(c => c.GetText()?.Trim() ?? "");
                sb.AppendLine(string.Join(" | ", cells));
            }
        }

        return sb.ToString();
    }

    private static string ExtractXlsx(string path)
    {
        using var stream = File.OpenRead(path);
        using var workbook = new XSSFWorkbook(stream);
        return ExtractWorkbook(workbook);
    }

    private static string ExtractXls(string path)
    {
        using var stream = File.OpenRead(path);
        using var workbook = new HSSFWorkbook(stream);
        return ExtractWorkbook(workbook);
    }

    private static string ExtractWorkbook(IWorkbook workbook)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < workbook.NumberOfSheets; i++)
        {
            var sheet = workbook.GetSheetAt(i);
            if (sheet is null) continue;

            sb.AppendLine($"【工作表】{sheet.SheetName}");
            for (var r = sheet.FirstRowNum; r <= sheet.LastRowNum; r++)
            {
                var row = sheet.GetRow(r);
                if (row is null) continue;

                var cells = new List<string>();
                for (var c = row.FirstCellNum; c < row.LastCellNum; c++)
                {
                    var cell = row.GetCell(c);
                    if (cell is null) continue;
                    var value = cell.CellType switch
                    {
                        CellType.Numeric => cell.NumericCellValue.ToString("G"),
                        CellType.Boolean => cell.BooleanCellValue.ToString(),
                        CellType.Formula => cell.ToString() ?? "",
                        _ => cell.ToString() ?? ""
                    };
                    if (!string.IsNullOrWhiteSpace(value))
                        cells.Add(value.Trim());
                }

                if (cells.Count > 0)
                    sb.AppendLine(string.Join("\t", cells));
            }

            sb.AppendLine();
        }

        return sb.ToString();
    }

    private static string Normalize(string text)
        => string.Join('\n',
            text.Replace("\r\n", "\n")
                .Replace('\r', '\n')
                .Split('\n')
                .Select(l => l.TrimEnd())
                .Where(l => !string.IsNullOrWhiteSpace(l)));
}
