using DevExpress.XtraEditors;

namespace ProcureFlow.WinUI.Infrastructure;

/// <summary>Gösterge panelindeki tıklanabilir özet kartı.</summary>
public sealed class KpiTile : PanelControl
{
    private readonly LabelControl _title = new();
    private readonly LabelControl _value = new();
    private readonly LabelControl _hint = new();

    public KpiTile(string title, Color accent)
    {
        Dock = DockStyle.Fill;
        Margin = new Padding(4);
        Padding = new Padding(12, 8, 8, 8);
        BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.Simple;

        var bar = new Panel { Dock = DockStyle.Left, Width = 4, BackColor = accent };

        _title.Text = title;
        _title.Dock = DockStyle.Top;
        _title.Appearance.ForeColor = Color.Gray;
        _title.Padding = new Padding(8, 0, 0, 0);

        _value.Dock = DockStyle.Top;
        _value.AutoSizeMode = LabelAutoSizeMode.Vertical;
        _value.Appearance.Font = new Font("Segoe UI Semibold", 18f);
        _value.Padding = new Padding(8, 2, 0, 0);

        _hint.Dock = DockStyle.Top;
        _hint.Appearance.ForeColor = Color.Gray;
        _hint.Padding = new Padding(8, 0, 0, 0);

        Controls.Add(_hint);
        Controls.Add(_value);
        Controls.Add(_title);
        Controls.Add(bar);

        foreach (Control c in new Control[] { this, _title, _value, _hint })
            c.Click += (_, _) => Clicked?.Invoke();
    }

    public event Action? Clicked;

    public void SetValue(string value, string hint = "", Color? valueColor = null)
    {
        _value.Text = value;
        _hint.Text = hint;
        _value.Appearance.ForeColor = valueColor ?? Color.Empty;
        Cursor = Clicked is null ? Cursors.Default : Cursors.Hand;
    }
}
