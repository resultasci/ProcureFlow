using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;

namespace ProcureFlow.WinUI.Infrastructure;

/// <summary>
/// Gösterge panelindeki tıklanabilir özet kartı: başlık, büyük değer, simge ve kısa açıklama.
/// Fare üzerine gelince kenarlık vurgulanır.
/// </summary>
public sealed class KpiTile : PanelControl
{
    private readonly LabelControl _title = new();
    private readonly LabelControl _value = new();
    private readonly LabelControl _hint = new();
    private readonly PictureEdit _icon = new();
    private readonly Func<Color> _accent;
    private Func<Color>? _valueColor;

    public KpiTile(string title, Func<Color> accent, string iconKey)
    {
        _accent = accent;
        Dock = DockStyle.Fill;
        Margin = new Padding(6);
        Padding = new Padding(16, 12, 12, 10);
        BorderStyle = BorderStyles.Simple;

        _icon.Dock = DockStyle.Right;
        _icon.Width = 40;
        _icon.BorderStyle = BorderStyles.NoBorder;
        _icon.BackColor = Color.Transparent;
        _icon.Properties.ShowMenu = false;
        _icon.Properties.AllowFocused = false;
        _icon.Properties.ReadOnly = true;
        _icon.Properties.SizeMode = PictureSizeMode.Zoom;
        _icon.Properties.Appearance.BackColor = Color.Transparent;
        _icon.SvgImage = Icons.Get(iconKey);
        _icon.Properties.SvgImageSize = new Size(32, 32);

        _title.Text = title.ToUpper(new System.Globalization.CultureInfo("tr-TR"));
        _title.Dock = DockStyle.Top;
        _title.Appearance.BindForeColor(() => StatusColors.Muted);
        _title.Appearance.Font = new Font("Segoe UI Semibold", 8.25f);

        _value.Dock = DockStyle.Top;
        _value.AutoSizeMode = LabelAutoSizeMode.Vertical;
        _value.Appearance.Font = new Font("Segoe UI Semibold", 20f);
        _value.Padding = new Padding(0, 2, 0, 0);

        _hint.Dock = DockStyle.Top;
        _hint.AllowHtmlString = true;
        _hint.AutoSizeMode = LabelAutoSizeMode.Vertical;
        _hint.Appearance.BindForeColor(() => StatusColors.Muted);

        // Tema değişince vurgu rengi yeniden hesaplanır.
        DevExpress.LookAndFeel.UserLookAndFeel.Default.StyleChanged += OnThemeChanged;

        Controls.Add(_hint);
        Controls.Add(_value);
        Controls.Add(_title);
        Controls.Add(_icon);

        foreach (Control c in new Control[] { this, _title, _value, _hint, _icon })
        {
            c.Click += (_, _) => Clicked?.Invoke();
            c.MouseEnter += (_, _) => SetHover(true);
            c.MouseLeave += (_, _) => SetHover(false);
        }
    }

    public event Action? Clicked;

    private bool _hover;

    private void SetHover(bool hover)
    {
        if (Clicked is null || _hover == hover) return;
        _hover = hover;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        // Sol kenarda renkli şerit; tıklanabilir kartta fare üzerindeyken çerçeve de vurgulanır.
        using var accent = new SolidBrush(_accent());
        e.Graphics.FillRectangle(accent, 0, 0, 4, Height);
        if (_hover)
        {
            using var pen = new Pen(_accent(), 2);
            e.Graphics.DrawRectangle(pen, 1, 1, Width - 3, Height - 3);
        }
    }

    private void OnThemeChanged(object? sender, EventArgs e)
    {
        _value.Appearance.ForeColor = _valueColor?.Invoke() ?? Color.Empty;
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) DevExpress.LookAndFeel.UserLookAndFeel.Default.StyleChanged -= OnThemeChanged;
        base.Dispose(disposing);
    }

    public void SetValue(string value, string hint = "", Func<Color>? valueColor = null)
    {
        _value.Text = value;
        _hint.Text = hint;
        _valueColor = valueColor;
        _value.Appearance.ForeColor = valueColor?.Invoke() ?? Color.Empty;
        Cursor = Clicked is null ? Cursors.Default : Cursors.Hand;
    }
}
