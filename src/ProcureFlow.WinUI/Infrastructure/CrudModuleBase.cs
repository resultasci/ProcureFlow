using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using Microsoft.EntityFrameworkCore;
using ProcureFlow.Business.Services.Interfaces;
using ProcureFlow.DataAccess.Context;
using ProcureFlow.Entities.Common;

namespace ProcureFlow.WinUI.Infrastructure;

/// <summary>
/// Ana veri ekranlarının generic atası: liste, yeni, düzenle, sil, yenile ve Excel'e aktar.
/// Alt sınıflar sütunları ve düzenleme penceresini tanımlar.
/// </summary>
public abstract class CrudModuleBase<T, TService> : ModuleBase
    where T : BaseEntity
    where TService : ICrudService<T>
{
    protected readonly GridControl Grid;
    protected readonly GridView View;

    protected CrudModuleBase(IServiceProvider services) : base(services)
    {
        (Grid, View) = GridSetup.CreateReadOnlyGrid();
        Controls.Add(Grid);
        Grid.BringToFront();

        AddButton("Yeni", Icons.Add, NewAsync);
        AddButton("Düzenle", Icons.Edit, EditAsync);
        AddButton("Sil", Icons.Delete, DeleteAsync);
        AddToolbarSeparator();
        AddButton("Yenile", Icons.Refresh, LoadDataAsync);
        AddButton("Excel'e Aktar", Icons.Excel, () => { Grid.ExportToExcel(FindForm()!, Caption); return Task.CompletedTask; });

        View.DoubleClick += async (_, _) => await RunAsync(EditAsync);
        ConfigureColumns(View);
    }

    protected TService Service => Get<TService>();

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
        var focusedId = View.Focused<T>()?.Id;
        Grid.DataSource = await LoadListAsync();
        if (focusedId is not null) FocusRow(focusedId.Value);
    }

    protected void FocusRow(int id)
    {
        for (var handle = 0; handle < View.DataRowCount; handle++)
        {
            if (View.GetRow(handle) is T row && row.Id == id)
            {
                View.FocusedRowHandle = handle;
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
        }
    }

    private async Task EditAsync()
    {
        var row = View.Focused<T>();
        if (row is null) return;

        // Düzenleme her zaman veritabanındaki güncel kayıt üzerinde yapılır.
        var entity = await Service.GetByIdAsync(row.Id);
        if (await ShowEditorAsync(entity, isNew: false))
            await LoadDataAsync();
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
        var row = View.Focused<T>();
        if (row is null) return;
        if (!Messages.Confirm(FindForm(), $"Seçili {EntityName} silinsin mi?\n\n{row}")) return;

        await Service.DeleteAsync(row.Id);
        await LoadDataAsync();
    }
}
