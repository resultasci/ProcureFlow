using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using ProcureFlow.Business.Auditing;
using ProcureFlow.Business.Common;
using ProcureFlow.WinUI.Infrastructure;

namespace ProcureFlow.WinUI.Modules;

/// <summary>
/// Sistemdeki tüm ekleme, güncelleme ve silmelerin kim/ne zaman/ne değişti dökümü (yalnızca yönetici).
/// Kayıtlar EF Core ara katmanı tarafından otomatik tutulur.
/// </summary>
public class AuditLogModule : ModuleBase
{
    private static readonly (string Text, int? Days)[] Periods =
    {
        ("Bugün", 0), ("Son 7 gün", 7), ("Son 30 gün", 30), ("Son 90 gün", 90), ("Tüm zamanlar", null)
    };

    private readonly GridControl _grid;
    private readonly GridView _view;
    private readonly ComboBoxEdit _period = new();
    private readonly ComboBoxEdit _entityType = new();
    private readonly LabelControl _summary = new();

    public AuditLogModule(IServiceProvider services) : base(services)
    {
        AddButton("Yenile", Icons.Refresh, LoadDataAsync, shortcut: Keys.F5);
        AddButton("Excel'e Aktar", Icons.Excel, () => { _grid!.ExportToExcel(FindForm()!, "HareketGecmisi"); return Task.CompletedTask; });
        AddToolbarSeparator();

        _period.Properties.TextEditStyle = DevExpress.XtraEditors.Controls.TextEditStyles.DisableTextEditor;
        _period.Properties.Items.AddRange(Periods.Select(p => p.Text).ToArray());
        _period.SelectedIndex = 2;
        _period.Width = 140;
        _period.SelectedIndexChanged += async (_, _) => await RunAsync(LoadDataAsync);
        AddToolbarControl(_period);

        _entityType.Properties.TextEditStyle = DevExpress.XtraEditors.Controls.TextEditStyles.DisableTextEditor;
        _entityType.Properties.Items.Add("Tüm kayıt türleri");
        _entityType.Properties.Items.AddRange(AuditService.EntityNames.Values.ToArray());
        _entityType.SelectedIndex = 0;
        _entityType.Width = 190;
        _entityType.SelectedIndexChanged += async (_, _) => await RunAsync(LoadDataAsync);
        AddToolbarControl(_entityType);

        _summary.Appearance.ForeColor = StatusColors.Muted;
        _summary.Padding = new Padding(8, 6, 0, 0);
        AddToolbarControl(_summary);

        (_grid, _view) = AuditGrid.Create(showRecordColumns: true);
        Controls.Add(_grid);
        _grid.BringToFront();
    }

    public override string Caption => "Hareket Geçmişi";
    public override string Description => "Kim, ne zaman, hangi kayıtta neyi değiştirdi? Tüm işlemler otomatik kayıt altındadır.";
    public override string IconKey => Icons.History;

    public override async Task LoadDataAsync()
    {
        var clock = Get<IDateTimeProvider>();
        var days = Periods[Math.Max(0, _period.SelectedIndex)].Days;
        var from = days is { } d ? clock.Today.AddDays(-d) : DateTime.MinValue;
        var to = clock.Today.AddDays(1);

        string? type = null;
        if (_entityType.SelectedIndex > 0)
            type = AuditService.EntityNames.First(kv => kv.Value == (string)_entityType.SelectedItem).Key;

        var entries = await Get<AuditService>().GetLogAsync(from, to, type);
        _grid.DataSource = entries;
        _summary.Text = entries.Count == 0
            ? string.Empty
            : $"{entries.Count} hareket · {entries.Select(e => e.UserName).Distinct().Count()} kullanıcı";
    }
}
