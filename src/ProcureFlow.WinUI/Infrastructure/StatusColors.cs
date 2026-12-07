using System.Drawing.Drawing2D;
using DevExpress.XtraGrid.Views.Grid;
using ProcureFlow.Entities.Enums;

namespace ProcureFlow.WinUI.Infrastructure;

/// <summary>Durum sütunlarını renkli rozetlerle göstererek listeyi bir bakışta okunur kılar.</summary>
public static class StatusColors
{
    // Koyu temada aynı tonlar zeminde kaybolduğu için her renk temaya göre açık ya da koyu tondan seçilir.
    public static bool IsDark => DevExpress.Utils.Frames.FrameHelper.IsDarkSkin(DevExpress.LookAndFeel.UserLookAndFeel.Default);

    public static Color Orange => IsDark ? Color.FromArgb(255, 170, 60) : Color.FromArgb(214, 110, 0);
    public static Color Blue => IsDark ? Color.FromArgb(110, 175, 255) : Color.FromArgb(30, 120, 215);
    public static Color Green => IsDark ? Color.FromArgb(110, 205, 125) : Color.FromArgb(36, 140, 70);
    public static Color Red => IsDark ? Color.FromArgb(255, 115, 115) : Color.FromArgb(200, 45, 45);
    public static Color Gray => IsDark ? Color.FromArgb(165, 172, 184) : Color.FromArgb(110, 118, 130);
    public static Color Purple => IsDark ? Color.FromArgb(195, 150, 255) : Color.FromArgb(125, 55, 195);
    public static Color Teal => IsDark ? Color.FromArgb(80, 200, 185) : Color.FromArgb(0, 140, 125);

    /// <summary>İkincil metinler (açıklama, tarih) için her iki temada da okunur gri.</summary>
    public static Color Muted => IsDark ? Color.FromArgb(160, 160, 160) : Color.FromArgb(110, 110, 110);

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
            using (var fill = new SolidBrush(Color.FromArgb(IsDark ? 55 : 36, color)))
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

    // ------------------------------------------------------------- tema değişiminde yeniden renklendirme

    private static readonly List<(WeakReference<DevExpress.Utils.AppearanceObject> Target, Func<Color> Color)> Bindings = new();

    static StatusColors() => DevExpress.LookAndFeel.UserLookAndFeel.Default.StyleChanged += (_, _) => Reapply();

    /// <summary>
    /// Yazı rengini temaya bağlar: açık/koyu tema değiştiğinde renk yeniden hesaplanır.
    /// Görünüm nesnesi zayıf referansla tutulur, kapanan ekranlar bellekte kalmaz.
    /// </summary>
    public static void BindForeColor(this DevExpress.Utils.AppearanceObject appearance, Func<Color> color)
    {
        appearance.ForeColor = color();
        lock (Bindings) Bindings.Add((new WeakReference<DevExpress.Utils.AppearanceObject>(appearance), color));
    }

    private static void Reapply()
    {
        lock (Bindings)
        {
            Bindings.RemoveAll(b => !b.Target.TryGetTarget(out _));
            foreach (var (target, color) in Bindings)
                if (target.TryGetTarget(out var appearance)) appearance.ForeColor = color();
        }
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
