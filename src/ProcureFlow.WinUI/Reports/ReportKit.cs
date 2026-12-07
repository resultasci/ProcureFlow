using System.Drawing;
using DevExpress.Drawing;
using DevExpress.Drawing.Printing;
using DevExpress.XtraPrinting;
using DevExpress.XtraReports.UI;

namespace ProcureFlow.WinUI.Reports;

/// <summary>
/// Raporların ortak görünümü (yazı tipleri, renkler, sayfa düzeni) ve kod ile rapor
/// oluştururken tekrar eden işler için yardımcılar.
/// </summary>
internal static class ReportKit
{
    public const string CompanyName = "ProcureFlow Demo İşletmesi";
    public const string CompanyLine = "Satın Alma Birimi  ·  Örnek Mah. Demo Cad. No:1  ·  Elazığ";

    public static readonly Color Accent = Color.FromArgb(30, 100, 190);
    public static readonly Color HeaderFill = Color.FromArgb(232, 240, 252);
    public static readonly Color Line = Color.FromArgb(205, 212, 222);
    public static readonly Color Muted = Color.FromArgb(105, 112, 125);

    /// <summary>A4 dikey sayfada kenar boşlukları düşüldükten sonra kalan genişlik (1/100 inç); yuvarlama payı bırakılmıştır, aksi halde içerik ikinci sayfaya taşar.</summary>
    // "PageWidth" adı XtraReport.PageWidth özelliğiyle çakıştığı için bu ad kullanılır.
    public const float ContentWidth = 720f;

    public static DXFont Font(float size, DXFontStyle style = DXFontStyle.Regular) => new("Segoe UI", size, style);

    public static void SetupPage(XtraReport report, string name)
    {
        report.PaperKind = DXPaperKind.A4;
        report.Margins = new DXMargins(50, 50, 45, 45);
        report.DisplayName = name;
        report.Font = Font(9f);
        report.ExportOptions.Pdf.DocumentOptions.Title = name;
        report.ExportOptions.Pdf.DocumentOptions.Author = CompanyName;
        report.ExportOptions.PrintPreview.DefaultFileName = name;
    }

    public static XRLabel Label(string text, float x, float y, float width, float height, DXFont? font = null, Color? color = null,
        TextAlignment align = TextAlignment.MiddleLeft)
        => new()
        {
            Text = text,
            BoundsF = new RectangleF(x, y, width, height),
            Font = font ?? Font(9f),
            ForeColor = color ?? Color.Black,
            TextAlignment = align,
            Padding = new PaddingInfo(2, 2, 0, 0),
            WordWrap = true,
            CanGrow = true
        };

    /// <summary>Şirket adı, belge başlığı ve sağ üstte belge no / tarih kutusundan oluşan antet.</summary>
    public static void AddLetterhead(Band band, string title, IEnumerable<(string Caption, string Value)> facts)
    {
        band.Controls.Add(Label(CompanyName, 0, 0, 420, 26, Font(15f, DXFontStyle.Bold), Accent));
        band.Controls.Add(Label(CompanyLine, 0, 26, 420, 18, Font(8f), Muted));
        band.Controls.Add(Label(title, 0, 56, 420, 34, Font(20f, DXFontStyle.Bold)));

        var y = 4f;
        foreach (var (caption, value) in facts)
        {
            band.Controls.Add(Label(caption, 450, y, 110, 20, Font(8.5f), Muted, TextAlignment.MiddleRight));
            band.Controls.Add(Label(value, 565, y, ContentWidth - 565, 20, Font(9f, DXFontStyle.Bold), align: TextAlignment.MiddleRight));
            y += 20;
        }

        band.Controls.Add(new XRLine { BoundsF = new RectangleF(0, 98, ContentWidth, 4), ForeColor = Accent, LineWidth = 2 });
    }

    /// <summary>Başlıklı bilgi kutusu (ör. "Tedarikçi" altında firma ve iletişim bilgileri).</summary>
    public static float AddInfoBlock(Band band, string caption, IEnumerable<string?> lines, float x, float y, float width)
    {
        band.Controls.Add(Label(caption.ToUpper(new System.Globalization.CultureInfo("tr-TR")), x, y, width, 18, Font(8f, DXFontStyle.Bold), Muted));
        y += 18;
        foreach (var line in lines.Where(l => !string.IsNullOrWhiteSpace(l)))
        {
            band.Controls.Add(Label(line!, x, y, width, 18));
            y += 18;
        }
        return y;
    }

    public sealed record Column(string Caption, string Expression, float Width, TextAlignment Align = TextAlignment.MiddleLeft, string? Format = null);

    /// <summary>Kalem tablosunun başlık satırını ve veri satırını (ifade bağlamalı) oluşturur.</summary>
    public static void AddItemsTable(XtraReport report, IReadOnlyList<Column> columns)
    {
        var header = new PageHeaderBand { HeightF = 26 };
        var headerTable = new XRTable { BoundsF = new RectangleF(0, 0, ContentWidth, 26), BackColor = HeaderFill, Font = Font(8.5f, DXFontStyle.Bold) };
        var headerRow = new XRTableRow();
        foreach (var column in columns)
            headerRow.Cells.Add(new XRTableCell { Text = column.Caption, WidthF = column.Width, TextAlignment = column.Align, Padding = new PaddingInfo(5, 5, 0, 0) });
        headerTable.Rows.Add(headerRow);
        header.Controls.Add(headerTable);

        var detail = new DetailBand { HeightF = 24 };
        var table = new XRTable
        {
            BoundsF = new RectangleF(0, 0, ContentWidth, 24),
            Borders = BorderSide.Bottom,
            BorderColor = Line
        };
        var row = new XRTableRow();
        foreach (var column in columns)
        {
            var cell = new XRTableCell
            {
                WidthF = column.Width,
                TextAlignment = column.Align,
                Padding = new PaddingInfo(5, 5, 0, 0),
                CanGrow = true,
                WordWrap = true
            };
            cell.ExpressionBindings.Add(new ExpressionBinding("BeforePrint", "Text", column.Expression));
            if (column.Format is not null) cell.TextFormatString = column.Format;
            row.Cells.Add(cell);
        }
        table.Rows.Add(row);
        detail.Controls.Add(table);

        report.Bands.Add(header);
        report.Bands.Add(detail);
    }

    /// <summary>Sağa hizalı ara toplam / KDV / genel toplam satırları.</summary>
    public static float AddTotals(Band band, float y, IEnumerable<(string Caption, decimal Amount, bool Strong)> rows)
    {
        foreach (var (caption, amount, strong) in rows)
        {
            if (strong)
                band.Controls.Add(new XRLine { BoundsF = new RectangleF(ContentWidth - 260, y, 260, 4), ForeColor = Accent, LineWidth = 1 });
            var font = strong ? Font(11f, DXFontStyle.Bold) : Font(9f);
            band.Controls.Add(Label(caption, ContentWidth - 260, y + 2, 130, 22, font, strong ? Color.Black : Muted, TextAlignment.MiddleRight));
            band.Controls.Add(Label($"{amount:N2} ₺", ContentWidth - 130, y + 2, 130, 22, font, align: TextAlignment.MiddleRight));
            y += strong ? 28 : 22;
        }
        return y;
    }

    public static void AddPageFooter(XtraReport report, string note)
    {
        var footer = new PageFooterBand { HeightF = 30 };
        footer.Controls.Add(new XRLine { BoundsF = new RectangleF(0, 0, ContentWidth, 2), ForeColor = Line });
        footer.Controls.Add(Label(note, 0, 6, 520, 20, Font(7.5f), Muted));
        footer.Controls.Add(new XRPageInfo
        {
            BoundsF = new RectangleF(ContentWidth - 200, 6, 200, 20),
            PageInfo = PageInfo.NumberOfTotal,
            TextFormatString = "Sayfa {0} / {1}",
            Font = Font(7.5f),
            ForeColor = Muted,
            TextAlignment = TextAlignment.MiddleRight
        });
        report.Bands.Add(footer);
    }

    /// <summary>İmza alanları (ör. Hazırlayan / Onaylayan).</summary>
    public static void AddSignatures(Band band, float y, params string[] roles)
    {
        var width = ContentWidth / roles.Length;
        for (var i = 0; i < roles.Length; i++)
        {
            var x = i * width + 20;
            band.Controls.Add(new XRLine { BoundsF = new RectangleF(x, y + 40, width - 40, 2), ForeColor = Line });
            band.Controls.Add(Label(roles[i], x, y + 44, width - 40, 18, Font(8.5f), Muted, TextAlignment.MiddleCenter));
        }
    }
}
