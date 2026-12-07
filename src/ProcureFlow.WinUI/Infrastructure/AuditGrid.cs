using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using ProcureFlow.Business.Auditing;
using ProcureFlow.Entities.Auditing;

namespace ProcureFlow.WinUI.Infrastructure;

/// <summary>Hareket geçmişi listesi: zaman, kullanıcı, işlem, kayıt ve değişen alanlar (çok satırlı).</summary>
public static class AuditGrid
{
    public static (GridControl Grid, GridView View) Create(bool showRecordColumns)
    {
        var (grid, view) = GridSetup.CreateReadOnlyGrid(emptyText: "Bu aralıkta kayıtlı hareket yok.");
        view.OptionsView.RowAutoHeight = true;

        var time = view.Date(nameof(AuditEntry.Timestamp), "Zaman", 130);
        time.DisplayFormat.FormatString = "dd.MM.yyyy HH:mm";
        view.Text(nameof(AuditEntry.UserName), "Kullanıcı", 150);
        var action = view.Text(nameof(AuditEntry.ActionText), "İşlem", 115);
        if (showRecordColumns)
        {
            view.Text(nameof(AuditEntry.EntityTypeText), "Kayıt Türü", 130);
            view.Text(nameof(AuditEntry.EntityLabel), "Kayıt", 220);
        }
        else
        {
            view.Text(nameof(AuditEntry.EntityTypeText), "Kayıt", 130);
        }

        var changes = view.Text(nameof(AuditEntry.Changes), "Değişiklikler", 420);
        var memo = new DevExpress.XtraEditors.Repository.RepositoryItemMemoEdit { WordWrap = true };
        grid.RepositoryItems.Add(memo);
        changes.ColumnEdit = memo;

        view.RowCellStyle += (_, e) =>
        {
            if (e.Column != action || view.GetRow(e.RowHandle) is not AuditEntry entry) return;
            e.Appearance.ForeColor = entry.Action switch
            {
                AuditAction.Eklendi => StatusColors.Green,
                AuditAction.Silindi => StatusColors.Red,
                _ => StatusColors.Blue
            };
            e.Appearance.FontStyleDelta = FontStyle.Bold;
        };
        return (grid, view);
    }
}
