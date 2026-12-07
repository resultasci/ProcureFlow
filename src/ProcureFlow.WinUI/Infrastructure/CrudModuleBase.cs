using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Base;
using DevExpress.XtraGrid.Views.Grid;
using Microsoft.EntityFrameworkCore;
using ProcureFlow.Business.Services.Interfaces;
using ProcureFlow.DataAccess.Context;
using ProcureFlow.Entities.Common;

namespace ProcureFlow.WinUI.Infrastructure;

/// <summary>
/// Ana veri ekranlarının generic atası: liste, yeni, düzenle, sil, yenile ve Excel'e aktar.
/// Alt sınıflar sütunları ve düzenleme penceresini tanımlar. Liste ya da kart görünümünde çalışır;
/// işlemler her zaman o an etkin olan görünümdeki seçili kayıt üzerinde yapılır.
/// </summary>
public abstract class CrudModuleBase<T, TService> : ModuleBase
    where T : BaseEntity
    where TService : ICrudService<T>
{
    protected readonly GridControl Grid;
    protected readonly GridView View;

    protected CrudModuleBase(IServiceProvider services) : base(services)
    {
        (Grid, View) = GridSetup.CreateReadOnlyGrid(emptyText: $"Henüz {EntityName} kaydı yok. \"Yeni\" ile ilk kaydı ekleyin.");
        Controls.Add(Grid);
        Grid.BringToFront();

        // Yetkisi olmayan kullanıcı tanımları yalnızca görüntüler; ekleme/düzenleme/silme düğmeleri gizlenir.
        var canModify = Service.CanModify;
        if (canModify)
        {
            AddButton("Yeni", Icons.Add, NewAsync, shortcut: Keys.Control | Keys.N, primary: true);
            AddButton("Düzenle", Icons.Edit, EditAsync, shortcut: Keys.F2);
            AddButton("Sil", Icons.Delete, DeleteAsync);
        }
        AddButton("Geçmiş", Icons.History, () => ActiveView.Focused<T>() is { } row ? ShowHistoryAsync(typeof(T).Name, row.Id, Caption) : Task.CompletedTask,
            "Seçili kayıtta kimin ne zaman neyi değiştirdiğini gösterir.", showOverlay: false);
        AddToolbarSeparator();
        AddButton("Yenile", Icons.Refresh, LoadDataAsync, shortcut: Keys.F5);
        AddButton("Excel'e Aktar", Icons.Excel, () => { Grid.ExportToExcel(FindForm()!, Caption); return Task.CompletedTask; });

        if (canModify) View.DoubleClick += async (_, _) => await RunAsync(EditAsync);
        ConfigureColumns(View);
    }

    protected TService Service => Get<TService>();

    /// <summary>O an gösterilen görünüm (liste ya da kart).</summary>
    protected ColumnView ActiveView => (ColumnView)Grid.MainView;

    /// <summary>Kullanıcıya gösterilen tekil varlık adı (ör. "tedarikçi").</summary>
    protected abstract string EntityName { get; }

    protected abstract void ConfigureColumns(GridView view);
    protected abstract T CreateNew();
    protected abstract Task<EntityEditForm<T>> CreateEditorAsync(T entity, bool isNew);

    protected virtual Task<List<T>> LoadListAsync() => Service.GetAllAsync();

    /// <summary>Kaydetme davranışı; alt sınıflar ilişkili verileri de kaydetmek için genişletebilir.</summary>
    protected virtual async Task SaveAsync(T entity, bool isNew)
    {
        if (isNew) await Service.AddAsync(entity);
        else await Service.UpdateAsync(entity);
    }

    public override async Task LoadDataAsync()
    {
        var focusedId = ActiveView.Focused<T>()?.Id;
        Grid.DataSource = await LoadListAsync();
        if (focusedId is not null) FocusRow(focusedId.Value);
    }

    protected override bool FocusEntity(int id) => ActiveView.FocusEntity<T>(id);

    protected void FocusRow(int id)
    {
        var view = ActiveView;
        for (var handle = 0; handle < view.DataRowCount; handle++)
        {
            if (view.GetRow(handle) is T row && row.Id == id)
            {
                view.FocusedRowHandle = handle;
                return;
            }
        }
    }

    private async Task NewAsync()
    {
        var entity = CreateNew();
        if (await ShowEditorAsync(entity, isNew: true))
        {
            await LoadDataAsync();
            FocusRow(entity.Id);
            Messages.Toast(FindForm(), $"Yeni {EntityName} kaydedildi.");
        }
    }

    protected async Task EditAsync()
    {
        if (!Service.CanModify) return;
        var row = ActiveView.Focused<T>();
        if (row is null) return;

        // Düzenleme her zaman veritabanındaki güncel kayıt üzerinde yapılır.
        var entity = await Service.GetByIdAsync(row.Id);
        if (await ShowEditorAsync(entity, isNew: false))
        {
            await LoadDataAsync();
            Messages.Toast(FindForm(), "Değişiklikler kaydedildi.");
        }
    }

    private async Task<bool> ShowEditorAsync(T entity, bool isNew)
    {
        using var form = await CreateEditorAsync(entity, isNew);
        var saved = form.ShowDialog(FindForm()) == DialogResult.OK;
        if (!saved) DiscardChanges(entity);
        return saved;
    }

    /// <summary>Vazgeçilen düzenlemeyi geri alır, böylece bir sonraki kayıtta istemeden yazılmaz.</summary>
    private void DiscardChanges(T entity)
    {
        var entry = Get<ProcureFlowDbContext>().Entry(entity);
        switch (entry.State)
        {
            case EntityState.Added:
                entry.State = EntityState.Detached;
                break;
            case EntityState.Modified:
            case EntityState.Unchanged:
                entry.Reload();
                break;
        }
    }

    private async Task DeleteAsync()
    {
        var row = ActiveView.Focused<T>();
        if (row is null) return;
        if (!Messages.Confirm(FindForm(), $"Seçili {EntityName} silinsin mi?\n\n{row}")) return;

        await Service.DeleteAsync(row.Id);
        await LoadDataAsync();
        Messages.Toast(FindForm(), $"{row} silindi.");
    }
}
