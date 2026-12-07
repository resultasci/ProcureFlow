using DevExpress.XtraPrinting;
using DevExpress.XtraReports.UI;
using ProcureFlow.Entities.Documents;
using static ProcureFlow.WinUI.Reports.ReportKit;

namespace ProcureFlow.WinUI.Reports;

/// <summary>
/// Teklif, sipariş ve fatura gibi ticari belgelerin yazdırılabilir çıktısı için generic soyut ata.
/// Antet, tedarikçi bilgisi, kalem tablosu, toplamlar ve sayfa altı burada bir kez tanımlanır;
/// alt sınıflar yalnızca belgeye özgü başlık bilgilerini ve alt kısmı ekler (Template Method).
/// </summary>
public abstract class DocumentReport<TDocument, TItem> : XtraReport
    where TDocument : CommercialDocument<TItem>
    where TItem : LineItem
{
    protected DocumentReport(TDocument document)
    {
        Document = document;
        SetupPage(this, $"{document.DocumentTypeName} {document.DocumentNo}");

        var header = new ReportHeaderBand { HeightF = 210 };
        AddLetterhead(header, Title, HeaderFacts());
        var left = AddInfoBlock(header, "Tedarikçi", new[]
        {
            document.Supplier.CompanyName,
            $"Vergi No: {document.Supplier.TaxNumber}",
            document.Supplier.Address,
            string.Join("  ·  ", new[] { document.Supplier.City, document.Supplier.Phone, document.Supplier.Email }.Where(s => !string.IsNullOrWhiteSpace(s)))
        }, 0, 116, 400);
        var right = AddInfoBlock(header, "Belge Bilgileri", DetailLines(), 430, 116, ContentWidth - 430);
        header.HeightF = Math.Max(left, right) + 14;
        Bands.Add(header);

        AddItemsTable(this, new[]
        {
            new Column("Kod", "[Product.Code]", 70),
            new Column("Ürün / Hizmet", "[Product.Name]", 220),
            new Column("Miktar", "[Quantity]", 65, TextAlignment.MiddleRight, "{0:N2}"),
            new Column("Birim", "[Product.Unit]", 55),
            new Column("Birim Fiyat", "[UnitPrice]", 95, TextAlignment.MiddleRight, "{0:N2}"),
            new Column("KDV %", "[VatRate]", 50, TextAlignment.MiddleRight, "{0:0.#}"),
            new Column("Tutar", "[LineTotal]", 165, TextAlignment.MiddleRight, "{0:N2} ₺")
        });

        var footer = new ReportFooterBand { HeightF = 220 };
        var y = AddTotals(footer, 12, new[]
        {
            ("Ara toplam", document.SubTotal, false),
            ("İndirim", document.DiscountTotal, false),
            ("KDV", document.VatTotal, false),
            ("Genel toplam", document.GrandTotal, true)
        });
        if (!string.IsNullOrWhiteSpace(document.Notes))
            footer.Controls.Add(Label("Not: " + document.Notes, 0, 12, 420, 40, Font(8.5f), Muted));
        BuildFooter(footer, y + 16);
        Bands.Add(footer);

        AddPageFooter(this, $"{document.DocumentTypeName} {document.DocumentNo}  ·  {DateTime.Now:dd.MM.yyyy HH:mm} tarihinde ProcureFlow ile oluşturuldu.");
        DataSource = document.Items.ToList();
    }

    protected TDocument Document { get; }

    /// <summary>Antetteki büyük başlık (ör. "SATIN ALMA SİPARİŞİ").</summary>
    protected abstract string Title { get; }

    /// <summary>Sağ üstteki kısa bilgiler; varsayılan olarak belge no ve tarih.</summary>
    protected virtual IEnumerable<(string Caption, string Value)> HeaderFacts()
    {
        yield return ($"{Document.DocumentTypeName} No", Document.DocumentNo);
        yield return ("Tarih", Document.DocumentDate.ToString("dd.MM.yyyy"));
    }

    /// <summary>Belgeye özgü ayrıntılar (teslim tarihi, vade, bağlı talep...).</summary>
    protected abstract IEnumerable<string?> DetailLines();

    /// <summary>Toplamların altına eklenecek içerik (imza alanı, ödeme bilgisi...).</summary>
    protected virtual void BuildFooter(ReportFooterBand footer, float y) { }
}

/// <summary>Tedarikçiye gönderilecek, imza alanlı satın alma siparişi formu.</summary>
public sealed class PurchaseOrderReport : DocumentReport<PurchaseOrder, PurchaseOrderItem>
{
    public PurchaseOrderReport(PurchaseOrder order) : base(order) { }

    protected override string Title => "SATIN ALMA SİPARİŞİ";

    protected override IEnumerable<(string Caption, string Value)> HeaderFacts()
    {
        foreach (var fact in base.HeaderFacts()) yield return fact;
        yield return ("Durum", Infrastructure.EnumTexts.Get(Document.Status));
    }

    protected override IEnumerable<string?> DetailLines()
    {
        yield return Document.ExpectedDeliveryDate is { } date ? $"Beklenen teslim: {date:dd.MM.yyyy}" : "Beklenen teslim: belirtilmedi";
        if (Document.PurchaseRequest is { } request) yield return $"Talep: {request.RequestNo} - {request.Title}";
        if (Document.Quotation is { } quotation) yield return $"Dayanak teklif: {quotation.DocumentNo}";
    }

    protected override void BuildFooter(ReportFooterBand footer, float y)
    {
        footer.Controls.Add(Label("Lütfen faturanızda sipariş numarasını belirtiniz. Teslimat, sipariş koşullarına uygun olarak yapılmalıdır.",
            0, y, ContentWidth, 20, Font(8.5f), Muted));
        AddSignatures(footer, y + 20, "Hazırlayan", "Satın Alma Yöneticisi", "Tedarikçi Onayı");
    }
}

/// <summary>Fatura dökümü: kalemler, ödeme durumu ve vade bilgisi.</summary>
public sealed class InvoiceReport : DocumentReport<Invoice, InvoiceItem>
{
    public InvoiceReport(Invoice invoice) : base(invoice) { }

    protected override string Title => "ALIŞ FATURASI";

    protected override IEnumerable<(string Caption, string Value)> HeaderFacts()
    {
        foreach (var fact in base.HeaderFacts()) yield return fact;
        yield return ("Vade", Document.DueDate.ToString("dd.MM.yyyy"));
        yield return ("Durum", Infrastructure.EnumTexts.Get(Document.Status));
    }

    protected override IEnumerable<string?> DetailLines()
    {
        if (Document.PurchaseOrder is { } order) yield return $"Sipariş: {order.DocumentNo}";
        var days = (Document.DueDate.Date - DateTime.Today).Days;
        yield return Document.RemainingAmount <= 0 ? "Fatura tamamen ödendi."
            : days >= 0 ? $"Vadeye {days} gün var." : $"Vadesi {-days} gün geçti.";
    }

    protected override void BuildFooter(ReportFooterBand footer, float y)
        => AddTotals(footer, y, new[]
        {
            ("Ödenen", Document.PaidAmount, false),
            ("Kalan borç", Document.RemainingAmount, true)
        });
}
