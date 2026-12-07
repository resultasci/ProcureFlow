using DevExpress.Data;
using DevExpress.Utils;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Columns;
using DevExpress.XtraGrid.Views.Grid;

namespace ProcureFlow.WinUI.Infrastructure;

/// <summary>Tüm ızgaralarda ortak görünüm ve davranış ayarları.</summary>
public static class GridSetup
{
    /// <param name="showFindPanel">Liste üstünde arama kutusu gösterilsin mi.</param>
    /// <param name="emptyText">Liste boşken ortada gösterilen yönlendirici mesaj.</param>
    public static (GridControl Grid, GridView View) CreateReadOnlyGrid(bool showFindPanel = true, string emptyText = "Henüz kayıt yok.")
    {
        var grid = new GridControl { Dock = DockStyle.Fill };
        var view = new GridView(grid);
        grid.MainView = view;
        grid.ViewCollection.Add(view);

        view.OptionsBehavior.Editable = false;
        view.OptionsBehavior.ReadOnly = true;
        view.OptionsView.ShowGroupPanel = false;
        view.OptionsView.ShowIndicator = false;
        // Modern, ferah görünüm: dikey çizgi yok, satırlar daha yüksek.
        view.OptionsView.ShowVerticalLines = DevExpress.Utils.DefaultBoolean.False;
        view.OptionsView.EnableAppearanceEvenRow = false;
        view.RowHeight = 34;
        view.ColumnPanelRowHeight = 34;
        view.OptionsView.ColumnAutoWidth = true;
        view.SetEmptyText(emptyText);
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

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<GridView, string> EmptyTexts = new();

    /// <summary>
    /// Liste boşken ortada gösterilecek mesajı ayarlar. Arama yapılmışsa "eşleşen kayıt yok" mesajı gösterilir.
    /// </summary>
    public static void SetEmptyText(this GridView view, string text)
    {
        if (!EmptyTexts.TryGetValue(view, out _))
        {
            view.CustomDrawEmptyForeground += (_, e) =>
            {
                if (view.RowCount > 0) return;
                var message = string.IsNullOrWhiteSpace(view.FindFilterText)
                    ? EmptyTexts.TryGetValue(view, out var t) ? t : string.Empty
                    : "Aramanızla eşleşen kayıt bulunamadı.";
                if (message.Length == 0) return;

                using var font = new Font(e.Appearance.GetFont().FontFamily, 11f);
                using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                var area = new Rectangle(e.Bounds.X + 20, e.Bounds.Y, e.Bounds.Width - 40, Math.Min(e.Bounds.Height, 160));
                e.Cache.DrawString(message, font, e.Cache.GetSolidBrush(StatusColors.Muted), area, format);
                e.Handled = true;
            };
        }
        EmptyTexts.AddOrUpdate(view, text);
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

    public static T? Focused<T>(this DevExpress.XtraGrid.Views.Base.ColumnView view) where T : class => view.GetFocusedRow() as T;

    /// <summary>Kimliği verilen kaydı bulup odaklar; listede yoksa false döner.</summary>
    public static bool FocusEntity<T>(this DevExpress.XtraGrid.Views.Base.ColumnView view, int id) where T : ProcureFlow.Entities.Common.BaseEntity
    {
        for (var handle = 0; handle < view.DataRowCount; handle++)
        {
            if (view.GetRow(handle) is T row && row.Id == id)
            {
                view.FocusedRowHandle = handle;
                return true;
            }
        }
        return false;
    }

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
