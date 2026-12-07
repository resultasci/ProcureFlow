using DevExpress.Drawing;
using DevExpress.XtraPrinting;
using DevExpress.XtraReports.UI;
using ProcureFlow.Business.Scoring;
using ProcureFlow.Entities.Requests;
using static ProcureFlow.WinUI.Reports.ReportKit;

namespace ProcureFlow.WinUI.Reports;

/// <summary>
/// Bir talebe gelen tekliflerin seçilen puanlama yöntemine göre karşılaştırma raporu.
/// Satın alma kararının gerekçesi olarak dosyalanabilir.
/// </summary>
public sealed class QuotationComparisonReport : XtraReport
{
    public QuotationComparisonReport(PurchaseRequest request, IReadOnlyList<QuotationComparison> rows, string strategyName)
    {
        SetupPage(this, $"Teklif Karşılaştırma {request.RequestNo}");

        var header = new ReportHeaderBand();
        AddLetterhead(header, "TEKLİF KARŞILAŞTIRMA", new[]
        {
            ("Talep No", request.RequestNo),
            ("Rapor tarihi", DateTime.Today.ToString("dd.MM.yyyy")),
            ("Teklif sayısı", rows.Count.ToString())
        });
        var y = AddInfoBlock(header, "Talep", new[]
        {
            request.Title,
            $"Departman: {request.Department?.Name}",
            request.NeededByDate is { } needed ? $"İhtiyaç tarihi: {needed:dd.MM.yyyy}" : null
        }, 0, 116, 400);
        var y2 = AddInfoBlock(header, "Değerlendirme yöntemi", new[] { strategyName }, 430, 116, ContentWidth - 430);
        header.HeightF = Math.Max(y, y2) + 14;
        Bands.Add(header);

        AddItemsTable(this, new[]
        {
            new Column("Tedarikçi", "[SupplierName]", 170),
            new Column("Teklif No", "[Quotation.DocumentNo]", 105),
            new Column("Toplam", "[GrandTotal]", 100, TextAlignment.MiddleRight, "{0:N2} ₺"),
            new Column("Teslim", "[DeliveryDays]", 55, TextAlignment.MiddleRight, "{0} gün"),
            new Column("Puan", "[SupplierRating]", 45, TextAlignment.MiddleRight, "{0:0.0}"),
            new Column("Fiyat", "[PriceScore]", 55, TextAlignment.MiddleRight, "{0:N1}"),
            new Column("Teslim P.", "[DeliveryScore]", 60, TextAlignment.MiddleRight, "{0:N1}"),
            new Column("Güven", "[RatingScore]", 55, TextAlignment.MiddleRight, "{0:N1}"),
            new Column("Skor", "[TotalScore]", 75, TextAlignment.MiddleRight, "{0:N1}")
        });

        // Önerilen teklif satırı kalın ve renkli yazılır.
        var detail = Bands.OfType<DetailBand>().Single();
        foreach (var table in detail.Controls.OfType<XRTable>())
            table.ExpressionBindings.Add(new ExpressionBinding("BeforePrint", "Font.Bold", "[IsRecommended]"));

        var footer = new ReportFooterBand { HeightF = 200 };
        var best = rows.FirstOrDefault(r => r.IsRecommended);
        var cheapest = rows.FirstOrDefault(r => r.IsBestPrice);
        var fy = 16f;
        if (best is not null)
        {
            footer.Controls.Add(Label("ÖNERİ", 0, fy, ContentWidth, 18, Font(8f, DXFontStyle.Bold), Muted));
            footer.Controls.Add(Label(
                $"{best.SupplierName} teklifi {best.TotalScore:N1} toplam skorla en uygun teklif olarak önerilmektedir " +
                $"({best.GrandTotal:N2} ₺, {best.DeliveryDays} gün teslim).", 0, fy + 18, ContentWidth, 36, Font(10f)));
            fy += 58;
        }
        if (cheapest is not null && best is not null && cheapest != best)
        {
            footer.Controls.Add(Label(
                $"En düşük fiyat {cheapest.SupplierName} teklifindedir ({cheapest.GrandTotal:N2} ₺); " +
                $"önerilen teklifle fark {best.GrandTotal - cheapest.GrandTotal:N2} ₺.", 0, fy, ContentWidth, 36, Font(9f), Muted));
            fy += 40;
        }
        AddSignatures(footer, fy + 10, "Satın Alma Uzmanı", "Satın Alma Yöneticisi");
        Bands.Add(footer);

        AddPageFooter(this, $"Talep {request.RequestNo}  ·  {DateTime.Now:dd.MM.yyyy HH:mm} tarihinde ProcureFlow ile oluşturuldu.");
        DataSource = rows.OrderByDescending(r => r.TotalScore).ToList();
    }
}
