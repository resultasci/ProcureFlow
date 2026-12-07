using DevExpress.XtraGrid.Views.Grid;
using ProcureFlow.Entities.Enums;

namespace ProcureFlow.WinUI.Infrastructure;

/// <summary>Durum sütunlarını renklendirerek listeyi bir bakışta okunur kılar.</summary>
public static class StatusColors
{
    private static readonly Color Orange = Color.FromArgb(230, 126, 0);
    private static readonly Color Blue = Color.FromArgb(25, 118, 210);
    private static readonly Color Green = Color.FromArgb(46, 125, 50);
    private static readonly Color Red = Color.FromArgb(198, 40, 40);
    private static readonly Color Gray = Color.Gray;
    private static readonly Color Purple = Color.FromArgb(123, 31, 162);

    public static Color? For(Enum status) => status switch
    {
        RequestStatus.Taslak => Gray,
        RequestStatus.OnayBekliyor => Orange,
        RequestStatus.Onaylandi => Blue,
        RequestStatus.Reddedildi => Red,
        RequestStatus.TeklifAsamasinda => Purple,
        RequestStatus.SiparisVerildi => Blue,
        RequestStatus.Tamamlandi => Green,
        RequestStatus.IptalEdildi => Gray,

        QuotationStatus.Beklemede => Orange,
        QuotationStatus.KabulEdildi => Green,
        QuotationStatus.Reddedildi => Red,
        QuotationStatus.SuresiDoldu => Gray,

        OrderStatus.Olusturuldu => Gray,
        OrderStatus.TedarikciyeGonderildi => Blue,
        OrderStatus.KismenTeslimAlindi => Orange,
        OrderStatus.TeslimAlindi => Green,
        OrderStatus.IptalEdildi => Gray,

        InvoiceStatus.Odenmedi => Red,
        InvoiceStatus.KismenOdendi => Orange,
        InvoiceStatus.Odendi => Green,
        InvoiceStatus.Iptal => Gray,
        _ => null
    };

    /// <summary>Belirtilen durum sütununu renkli ve kalın gösterir.</summary>
    public static void ColorizeStatusColumn(this GridView view, string fieldName)
    {
        view.RowCellStyle += (_, e) =>
        {
            if (e.Column.FieldName != fieldName || e.CellValue is not Enum status) return;
            if (For(status) is { } color)
            {
                e.Appearance.ForeColor = color;
                e.Appearance.FontStyleDelta = FontStyle.Bold;
            }
        };
    }
}
