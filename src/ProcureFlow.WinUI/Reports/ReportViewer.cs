using DevExpress.LookAndFeel;
using DevExpress.XtraReports.UI;

namespace ProcureFlow.WinUI.Reports;

/// <summary>Raporu önizleme penceresinde açar; buradan yazdırılabilir veya PDF/Excel olarak kaydedilebilir.</summary>
public static class ReportViewer
{
    public static void ShowPreview(XtraReport report)
    {
        using var tool = new ReportPrintTool(report);
        tool.PreviewRibbonForm.Text = report.DisplayName;
        tool.PreviewRibbonForm.WindowState = FormWindowState.Maximized;
        tool.ShowRibbonPreviewDialog(UserLookAndFeel.Default);
    }
}
