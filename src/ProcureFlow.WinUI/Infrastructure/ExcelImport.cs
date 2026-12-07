using System.Globalization;
using System.IO;
using System.Text;
using ClosedXML.Excel;
using ProcureFlow.Business.Common;
using ProcureFlow.Business.Import;

namespace ProcureFlow.WinUI.Infrastructure;

/// <summary>Excel (.xlsx) ve CSV dosyalarını içe aktarma tablosuna çevirir; boş şablon üretir.</summary>
public static class ExcelImport
{
    public const string FileFilter = "Excel veya CSV (*.xlsx;*.csv)|*.xlsx;*.csv";

    public static ImportTable Read(string path)
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();
        if (extension == ".xls")
            throw new BusinessRuleException("Eski .xls biçimi desteklenmiyor. Dosyayı Excel'de \"Farklı Kaydet → Excel Çalışma Kitabı (.xlsx)\" ile kaydedip yeniden deneyin.");
        try
        {
            return ImportTable.FromRows(extension == ".csv" ? ReadCsv(path) : ReadWorkbook(path));
        }
        catch (IOException)
        {
            throw new BusinessRuleException("Dosya okunamadı. Excel'de açıksa kapatıp yeniden deneyin.");
        }
        catch (Exception ex) when (ex is InvalidDataException or FormatException or ArgumentException)
        {
            throw new BusinessRuleException("Dosya geçerli bir Excel çalışma kitabı değil: " + ex.Message);
        }
    }

    private static List<IReadOnlyList<string?>> ReadWorkbook(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var workbook = new XLWorkbook(stream);
        var used = workbook.Worksheets.First().RangeUsed();
        if (used is null) return [];

        return used.Rows()
            .Select(row => (IReadOnlyList<string?>)row.Cells(1, used.ColumnCount()).Select(c => CellText(c.Value)).ToList())
            .ToList();
    }

    /// <summary>Sayılar kültürden bağımsız yazılır (1250.5); böylece ayırıcı karışıklığı olmaz.</summary>
    private static string? CellText(XLCellValue value)
    {
        if (value.IsBlank) return null;
        if (value.IsNumber) return Math.Round((decimal)value.GetNumber(), 6).ToString(CultureInfo.InvariantCulture);
        if (value.IsDateTime) return value.GetDateTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (value.IsBoolean) return value.GetBoolean() ? "Evet" : "Hayır";
        return value.IsText ? value.GetText() : value.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Türkçe Excel'in ";" ile, diğerlerinin "," ile ayırdığı CSV'leri okur (tırnaklı alanlar desteklenir).</summary>
    private static List<IReadOnlyList<string?>> ReadCsv(string path)
    {
        var lines = File.ReadAllLines(path, Encoding.UTF8).Where(l => l.Length > 0).ToList();
        if (lines.Count == 0) return [];
        var separator = lines[0].Count(ch => ch == ';') >= lines[0].Count(ch => ch == ',') ? ';' : ',';
        return lines.Select(line => (IReadOnlyList<string?>)SplitCsv(line, separator)).ToList();
    }

    private static List<string?> SplitCsv(string line, char separator)
    {
        var cells = new List<string?>();
        var sb = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (quoted)
            {
                if (ch == '"' && i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                else if (ch == '"') quoted = false;
                else sb.Append(ch);
            }
            else if (ch == '"') quoted = true;
            else if (ch == separator) { cells.Add(sb.ToString()); sb.Clear(); }
            else sb.Append(ch);
        }
        cells.Add(sb.ToString());
        return cells;
    }

    /// <summary>
    /// Boş şablon: ilk sayfada yalnızca başlıklar (zorunlular koyu ve "*"), ikinci sayfada sütun açıklamaları,
    /// örnek değerler, kurallar ve sistemde tanımlı kategoriler.
    /// </summary>
    public static void WriteTemplate(string path, string sheetName, IReadOnlyList<ImportColumn> columns, IEnumerable<string> categories)
    {
        using var workbook = new XLWorkbook();
        var data = workbook.Worksheets.Add(sheetName);
        for (var i = 0; i < columns.Count; i++)
        {
            var column = columns[i];
            var header = data.Cell(1, i + 1);
            header.Value = column.Required ? column.Header + " *" : column.Header;
            header.Style.Font.Bold = true;
            header.Style.Font.FontColor = XLColor.White;
            header.Style.Fill.BackgroundColor = column.Required ? XLColor.FromArgb(31, 78, 121) : XLColor.FromArgb(89, 125, 160);
            data.Column(i + 1).Width = Math.Max(14, Math.Max(column.Header.Length, column.Example.Length) + 4);
            // Vergi no ve kodlar metin olarak tutulur; baştaki sıfırlar kaybolmaz.
            if (column.Header is "Vergi No" or "Kod" or "Telefon") data.Column(i + 1).Style.NumberFormat.Format = "@";
        }
        data.SheetView.FreezeRows(1);

        var help = workbook.Worksheets.Add("Açıklamalar");
        string[] titles = ["Sütun", "Zorunlu", "Örnek", "Açıklama"];
        for (var i = 0; i < titles.Length; i++)
        {
            help.Cell(1, i + 1).Value = titles[i];
            help.Cell(1, i + 1).Style.Font.Bold = true;
        }
        for (var r = 0; r < columns.Count; r++)
        {
            help.Cell(r + 2, 1).Value = columns[r].Header;
            help.Cell(r + 2, 2).Value = columns[r].Required ? "Evet" : "";
            help.Cell(r + 2, 3).Value = columns[r].Example;
            help.Cell(r + 2, 4).Value = columns[r].Hint;
        }

        var next = columns.Count + 4;
        help.Cell(next, 1).Value = "Kurallar";
        help.Cell(next, 1).Style.Font.Bold = true;
        string[] rules =
        [
            "İlk satır başlık satırıdır; sütun sırası önemli değildir, tanınmayan sütunlar yok sayılır.",
            "Kayıt sistemde varsa güncellenir, yoksa eklenir. Boş bırakılan isteğe bağlı hücreler mevcut değeri değiştirmez.",
            "İçe aktarmadan önce önizleme gösterilir; hatalı satırlar atlanır, diğerleri tek seferde kaydedilir.",
            "Ondalıklar 1.250,50 veya 1250.50 biçiminde yazılabilir."
        ];
        for (var i = 0; i < rules.Length; i++) help.Cell(next + 1 + i, 1).Value = "• " + rules[i];

        next += rules.Length + 3;
        help.Cell(next, 1).Value = "Tanımlı kategoriler";
        help.Cell(next, 1).Style.Font.Bold = true;
        foreach (var (name, i) in categories.Select((n, i) => (n, i)))
            help.Cell(next + 1 + i, 1).Value = name;

        help.Column(1).Width = 24;
        help.Column(2).Width = 9;
        help.Column(3).Width = 30;
        help.Column(4).Width = 72;
        data.SetTabActive();
        workbook.SaveAs(path);
    }
}
