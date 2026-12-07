using System.Drawing.Drawing2D;
using DevExpress.XtraGrid.Views.Grid;
using ProcureFlow.Entities.Enums;

namespace ProcureFlow.WinUI.Infrastructure;

/// <summary>Durum sütunlarını renkli rozetlerle göstererek listeyi bir bakışta okunur kılar.</summary>
public static class StatusColors
{
    public static readonly Color Orange = Color.FromArgb(230, 126, 0);
    public static readonly Color Blue = Color.FromArgb(30, 120, 215);
    public static readonly Color Green = Color.FromArgb(36, 145, 72);
    public static readonly Color Red = Color.FromArgb(210, 50, 50);
    public static readonly Color Gray = Color.FromArgb(120, 128, 140);
    public static readonly Color Purple = Color.FromArgb(130, 60, 200);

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

    /// <summary>
    /// Belirtilen durum sütununu yuvarlak köşeli, açık zeminli renkli rozet olarak çizer.
    /// Hücre metni (Excel'e aktarma, arama) değişmez; yalnızca görünüm özelleştirilir.
    /// </summary>
    public static void ColorizeStatusColumn(this GridView view, string fieldName)
    {
        view.CustomDrawCell += (_, e) =>
        {
            if (e.Column.FieldName != fieldName || e.CellValue is not Enum status || For(status) is not { } color)
                return;

            var text = EnumTexts.Get(status);
            e.DisplayText = string.Empty;
            e.DefaultDraw(); // Seçili satır zemini ve kenarlıklar korunur.

            using var font = new Font(e.Appearance.GetFont(), FontStyle.Bold);
            var textSize = e.Cache.CalcTextSize(text, font).ToSize();
            var height = Math.Min(textSize.Height + 6, e.Bounds.Height - 4);
            var width = Math.Min(textSize.Width + 20, e.Bounds.Width - 8);
            var pill = new Rectangle(e.Bounds.X + 4, e.Bounds.Y + (e.Bounds.Height - height) / 2, width, height);

            var graphics = e.Cache.Graphics;
            var oldMode = graphics.SmoothingMode;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = RoundedRectangle(pill, height / 2))
            using (var fill = new SolidBrush(Color.FromArgb(40, color)))
                graphics.FillPath(fill, path);
            graphics.SmoothingMode = oldMode;

            using var format = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center,
                Trimming = StringTrimming.EllipsisCharacter,
                FormatFlags = StringFormatFlags.NoWrap
            };
            e.Cache.DrawString(text, font, e.Cache.GetSolidBrush(color), pill, format);
            e.Handled = true;
        };
    }

    internal static GraphicsPath RoundedRectangle(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();
        var d = Math.Max(1, Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height)));
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
