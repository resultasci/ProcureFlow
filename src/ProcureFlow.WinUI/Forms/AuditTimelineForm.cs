using DevExpress.XtraEditors;
using ProcureFlow.Business.Auditing;
using ProcureFlow.WinUI.Infrastructure;

namespace ProcureFlow.WinUI.Forms;

/// <summary>Tek bir kaydın (ve kalemlerinin) zaman çizelgesi: kim, ne zaman, neyi değiştirdi.</summary>
public sealed class AuditTimelineForm : XtraForm
{
    public AuditTimelineForm(string title, IReadOnlyList<AuditEntry> entries)
    {
        Text = $"{title} · Hareket Geçmişi";
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        Size = new Size(1100, 640);
        IconOptions.SvgImage = Icons.Get(Icons.History);

        var (grid, _) = AuditGrid.Create(showRecordColumns: false);
        grid.DataSource = entries;
        Controls.Add(grid);

        var footer = new LabelControl
        {
            Dock = DockStyle.Bottom,
            AutoSizeMode = LabelAutoSizeMode.None,
            Height = 34,
            Padding = new Padding(12, 0, 12, 0),
            Text = entries.Count == 0
                ? "Bu kayıt için henüz hareket yok (hareket geçmişi bu özellik eklendikten sonraki işlemleri kapsar)."
                : $"{entries.Count} hareket · en yeni üstte"
        };
        footer.Appearance.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Center;
        footer.Appearance.ForeColor = StatusColors.Muted;
        Controls.Add(footer);
    }
}
