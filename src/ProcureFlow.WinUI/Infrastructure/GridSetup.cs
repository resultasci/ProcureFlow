using DevExpress.Data;
using DevExpress.Utils;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Columns;
using DevExpress.XtraGrid.Views.Grid;

namespace ProcureFlow.WinUI.Infrastructure;

/// <summary>Tüm ızgaralarda ortak görünüm ve davranış ayarları.</summary>
public static class GridSetup
{
    public static (GridControl Grid, GridView View) CreateReadOnlyGrid(bool showFindPanel = true)
    {
        var grid = new GridControl { Dock = DockStyle.Fill };
        var view = new GridView(grid);
        grid.MainView = view;
        grid.ViewCollection.Add(view);

        view.OptionsBehavior.Editable = false;
        view.OptionsBehavior.ReadOnly = true;
        view.OptionsView.ShowGroupPanel = false;
        view.OptionsView.ShowIndicator = false;
        view.OptionsView.EnableAppearanceEvenRow = true;
        view.OptionsView.ColumnAutoWidth = true;
        view.OptionsSelection.EnableAppearanceFocusedCell = false;
        view.FocusRectStyle = DrawFocusRectStyle.RowFullFocus;
        view.OptionsFind.AlwaysVisible = showFindPanel;
        view.OptionsFind.FindNullPrompt = "Aramak için yazın...";
        view.OptionsMenu.EnableColumnMenu = true;

        // Enum değerlerini Türkçe göster.
        view.CustomColumnDisplayText += (_, e) =>
        {
            if (e.Value is Enum value)
                e.DisplayText = EnumTexts.Get(value);
        };

        return (grid, view);
    }

    public static GridColumn Text(this GridView view, string field, string caption, int width = 0)
    {
        var col = view.Columns.AddVisible(field, caption);
        if (width > 0) { col.Width = width; }
        return col;
    }

    public static GridColumn Money(this GridView view, string field, string caption, bool sum = false, int width = 110)
    {
        var col = view.Columns.AddVisible(field, caption);
        col.DisplayFormat.FormatType = FormatType.Numeric;
        col.DisplayFormat.FormatString = "n2";
        col.AppearanceCell.TextOptions.HAlignment = HorzAlignment.Far;
        col.Width = width;
        if (sum)
        {
            col.Summary.Add(SummaryItemType.Sum, field, "{0:n2}");
            view.OptionsView.ShowFooter = true;
        }
        return col;
    }

    public static GridColumn Number(this GridView view, string field, string caption, string format = "n2", int width = 90)
    {
        var col = view.Columns.AddVisible(field, caption);
        col.DisplayFormat.FormatType = FormatType.Numeric;
        col.DisplayFormat.FormatString = format;
        col.AppearanceCell.TextOptions.HAlignment = HorzAlignment.Far;
        col.Width = width;
        return col;
    }

    public static GridColumn Date(this GridView view, string field, string caption, int width = 95)
    {
        var col = view.Columns.AddVisible(field, caption);
        col.DisplayFormat.FormatType = FormatType.DateTime;
        col.DisplayFormat.FormatString = "dd.MM.yyyy";
        col.Width = width;
        return col;
    }

    public static GridColumn Bool(this GridView view, string field, string caption, int width = 60)
    {
        var col = view.Columns.AddVisible(field, caption);
        col.Width = width;
        return col;
    }

    public static T? Focused<T>(this GridView view) where T : class => view.GetFocusedRow() as T;

    /// <summary>Izgarayı kullanıcının seçtiği konuma Excel dosyası olarak aktarır.</summary>
    public static void ExportToExcel(this GridControl grid, IWin32Window owner, string defaultName)
    {
        using var dialog = new SaveFileDialog
        {
            Filter = "Excel Çalışma Kitabı (*.xlsx)|*.xlsx",
            FileName = $"{defaultName}_{DateTime.Now:yyyyMMdd_HHmm}.xlsx"
        };
        if (dialog.ShowDialog(owner) != DialogResult.OK) return;

        grid.ExportToXlsx(dialog.FileName);
        if (Messages.Confirm(owner, "Dosya kaydedildi. Şimdi açılsın mı?"))
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(dialog.FileName) { UseShellExecute = true });
    }
}
