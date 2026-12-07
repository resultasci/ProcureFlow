using DevExpress.XtraEditors.Repository;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Columns;
using DevExpress.XtraGrid.Views.Grid;

namespace ProcureFlow.WinUI.Infrastructure;

/// <summary>Kalem girişi yapılan düzenlenebilir ızgaralar için yardımcılar.</summary>
public static class EditableGrid
{
    public static (GridControl Grid, GridView View) Create(bool allowNewRows)
    {
        var (grid, view) = GridSetup.CreateReadOnlyGrid(showFindPanel: false);
        view.OptionsBehavior.Editable = true;
        view.OptionsBehavior.ReadOnly = false;
        view.OptionsSelection.EnableAppearanceFocusedCell = true;
        view.FocusRectStyle = DrawFocusRectStyle.CellFocus;
        view.OptionsView.NewItemRowPosition = allowNewRows ? NewItemRowPosition.Bottom : NewItemRowPosition.None;
        view.OptionsView.ShowFooter = true;
        view.NewItemRowText = "Yeni kalem eklemek için tıklayın";
        return (grid, view);
    }

    public static GridColumn ReadOnly(this GridColumn column)
    {
        column.OptionsColumn.AllowEdit = false;
        column.OptionsColumn.AllowFocus = false;
        column.AppearanceCell.BackColor = Color.FromArgb(12, 128, 128, 128);
        return column;
    }

    public static GridColumn WithSpin(this GridColumn column, decimal min = 0, decimal max = 999_999_999, int decimals = 2)
    {
        var spin = new RepositoryItemSpinEdit { MinValue = min, MaxValue = max, IsFloatValue = decimals > 0 };
        spin.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
        spin.DisplayFormat.FormatString = "n" + decimals;
        spin.EditFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
        spin.EditFormat.FormatString = "n" + decimals;
        column.ColumnEdit = spin;
        return column;
    }
}
