using DevExpress.LookAndFeel;
using DevExpress.Utils;
using DevExpress.XtraCharts;
using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using ProcureFlow.Business.Common;
using ProcureFlow.Business.Services;
using ProcureFlow.Entities.Enums;
using ProcureFlow.WinUI.Infrastructure;

namespace ProcureFlow.WinUI.Modules;

/// <summary>
/// Tedarikçi performans karnesi: zamanında teslim, fiyat sapması, iptal ve teklif kazanma oranlarından
/// hesaplanan otomatik puan ve not (A–D). Seçili tedarikçinin siparişleri ve ortalamaya göre profili altta.
/// </summary>
public class SupplierScorecardModule : ModuleBase
{
    private static readonly (string Text, int? Months)[] Periods = { ("Son 6 ay", 6), ("Son 12 ay", 12), ("Tüm zamanlar", null) };

    private readonly GridControl _grid;
    private readonly GridView _view;
    private readonly GridControl _ordersGrid;
    private readonly GridView _ordersView;
    private readonly ChartControl _radar = new() { Dock = DockStyle.Fill };
    private readonly Series _supplierSeries = new("Tedarikçi", ViewType.RadarArea);
    private readonly Series _averageSeries = new("Tüm tedarikçiler ortalaması", ViewType.RadarLine);
    private readonly ComboBoxEdit _period = new();
    private int? _pendingFocus;

    public SupplierScorecardModule(IServiceProvider services) : base(services)
    {
        if (Session.IsInRole(UserRole.SatinAlmaUzmani, UserRole.Yonetici))
            AddButton("Puanları Uygula", Icons.Approve, ApplyAsync,
                "Yeterli verisi olan tedarikçilerin puanını hesaplanan değerle günceller.\nTeklif karşılaştırmadaki puan kriteri bu değeri kullanır.", primary: true);
        AddButton("Yenile", Icons.Refresh, LoadDataAsync, shortcut: Keys.F5);
        AddButton("Excel'e Aktar", Icons.Excel, () => { _grid!.ExportToExcel(FindForm()!, "TedarikciKarnesi"); return Task.CompletedTask; });
        AddToolbarSeparator();
        _period.Properties.TextEditStyle = DevExpress.XtraEditors.Controls.TextEditStyles.DisableTextEditor;
        _period.Properties.Items.AddRange(Periods.Select(p => p.Text).ToArray());
        _period.SelectedIndex = 1;
        _period.Width = 130;
        _period.SelectedIndexChanged += async (_, _) => await RunAsync(LoadDataAsync);
        AddToolbarControl(_period);

        (_grid, _view) = GridSetup.CreateReadOnlyGrid(showFindPanel: false, emptyText: "Henüz sipariş geçmişi olan tedarikçi yok.");
        ConfigureGrid();

        (_ordersGrid, _ordersView) = GridSetup.CreateReadOnlyGrid(showFindPanel: false, emptyText: "Bu dönemde sipariş yok.");
        _ordersView.Text(nameof(SupplierOrderLine.DocumentNo), "Sipariş No", 110);
        _ordersView.Date(nameof(SupplierOrderLine.DocumentDate), "Tarih");
        _ordersView.Date(nameof(SupplierOrderLine.ExpectedDeliveryDate), "Beklenen Teslim");
        _ordersView.Date(nameof(SupplierOrderLine.DeliveredAt), "Teslim");
        _ordersView.Number(nameof(SupplierOrderLine.DelayDays), "Gecikme (gün)", "n0", 100);
        _ordersView.Money(nameof(SupplierOrderLine.Amount), "Tutar (₺, KDV hariç)", sum: true, width: 140);
        _ordersView.Text(nameof(SupplierOrderLine.Status), "Durum", 150);
        _ordersView.ColorizeStatusColumn(nameof(SupplierOrderLine.Status));
        _ordersView.RowCellStyle += (_, e) =>
        {
            if (e.Column.FieldName == nameof(SupplierOrderLine.DelayDays) && _ordersView.GetRow(e.RowHandle) is SupplierOrderLine { DelayDays: { } d })
            {
                e.Appearance.ForeColor = d > 0 ? StatusColors.Red : StatusColors.Green;
                e.Appearance.FontStyleDelta = FontStyle.Bold;
            }
        };

        ConfigureRadar();

        var split = new SplitContainerControl { Dock = DockStyle.Fill, Horizontal = false }.UseRatio(0.5);
        split.Panel1.Controls.Add(_grid);
        var bottom = new SplitContainerControl { Dock = DockStyle.Fill }.UseRatio(0.6);
        var ordersGroup = new GroupControl { Text = "Seçili Tedarikçinin Siparişleri", Dock = DockStyle.Fill };
        ordersGroup.Controls.Add(_ordersGrid);
        bottom.Panel1.Controls.Add(ordersGroup);
        bottom.Panel2.Controls.Add(_radar);
        split.Panel2.Controls.Add(bottom);
        Controls.Add(split);
        split.BringToFront();

        _view.FocusedRowObjectChanged += async (_, _) => await RunAsync(ShowDetailAsync, showOverlay: false);
        UserLookAndFeel.Default.StyleChanged += OnThemeChanged;
    }

    public override string Caption => "Tedarikçi Performansı";
    public override string Description => "Zamanında teslim, fiyat, iptal ve teklif kazanma oranlarından otomatik tedarikçi puanı.";
    public override string IconKey => Icons.Scorecard;

    private SupplierScore? Selected => _view.GetFocusedRow() as SupplierScore;
    private List<SupplierScore> Scores => _grid.DataSource as List<SupplierScore> ?? new();

    private DateTime? From
    {
        get
        {
            var months = Periods[Math.Max(0, _period.SelectedIndex)].Months;
            return months is { } m ? Get<IDateTimeProvider>().Today.AddMonths(-m) : null;
        }
    }

    private void ConfigureGrid()
    {
        _view.Text(nameof(SupplierScore.Grade), "Not", 50).AppearanceCell.TextOptions.HAlignment = HorzAlignment.Center;
        _view.Text(nameof(SupplierScore.Supplier), "Tedarikçi", 250);
        _view.Text(nameof(SupplierScore.City), "Şehir", 90);
        _view.Number(nameof(SupplierScore.OrderCount), "Sipariş", "n0", 70);
        _view.Number(nameof(SupplierScore.OnTimeRate), "Zamanında Teslim %", "n0", 140);
        _view.Number(nameof(SupplierScore.AverageDelayDays), "Ort. Gecikme (gün)", "n1", 130);
        _view.Number(nameof(SupplierScore.PriceDeviationPercent), "Fiyat Sapması %", "+0.0;-0.0;0", 120);
        _view.Number(nameof(SupplierScore.CancelRate), "İptal %", "n0", 70);
        _view.Number(nameof(SupplierScore.WinRate), "Teklif Kazanma %", "n0", 125);
        _view.Money(nameof(SupplierScore.Spend), "Alım (₺)", sum: true, width: 120);
        _view.Number(nameof(SupplierScore.Score), "Hesaplanan Puan", "n1", 120);
        _view.Number(nameof(SupplierScore.CurrentRating), "Kayıtlı Puan", "n1", 100);

        _view.RowCellStyle += (_, e) =>
        {
            if (_view.GetRow(e.RowHandle) is not SupplierScore s) return;
            switch (e.Column.FieldName)
            {
                case nameof(SupplierScore.Grade):
                case nameof(SupplierScore.Score):
                    e.Appearance.ForeColor = GradeColor(s.Grade);
                    e.Appearance.FontStyleDelta = FontStyle.Bold;
                    break;
                case nameof(SupplierScore.OnTimeRate) when s.OnTimeRate is { } r:
                    e.Appearance.ForeColor = r >= 85 ? StatusColors.Green : r >= 60 ? StatusColors.Orange : StatusColors.Red;
                    break;
                case nameof(SupplierScore.PriceDeviationPercent) when s.PriceDeviationPercent is { } d:
                    e.Appearance.ForeColor = d <= 0 ? StatusColors.Green : d > 10 ? StatusColors.Red : Color.Empty;
                    break;
                case nameof(SupplierScore.CancelRate) when s.CancelRate > 0:
                    e.Appearance.ForeColor = StatusColors.Red;
                    break;
            }
        };
    }

    private static Color GradeColor(string grade) => grade switch
    {
        "A" => StatusColors.Green,
        "B" => StatusColors.Teal,
        "C" => StatusColors.Orange,
        "D" => StatusColors.Red,
        _ => StatusColors.Muted
    };

    private void ConfigureRadar()
    {
        _radar.Series.AddRange(new[] { _supplierSeries, _averageSeries });
        _radar.Titles.Add(new ChartTitle { Text = "Performans Profili (0–100)" });
        _radar.Legend.AlignmentHorizontal = LegendAlignmentHorizontal.Center;
        _radar.Legend.AlignmentVertical = LegendAlignmentVertical.BottomOutside;
        _radar.Legend.Direction = LegendDirection.LeftToRight;
        if (_radar.Diagram is RadarDiagram diagram)
        {
            diagram.AxisY.WholeRange.Auto = false;
            diagram.AxisY.WholeRange.SetMinMaxValues(0, 100);
            diagram.AxisY.Label.Visible = false;
        }
        ApplyColors();
    }

    private void ApplyColors()
    {
        if (_supplierSeries.View is RadarAreaSeriesView area)
        {
            area.Color = Color.FromArgb(150, StatusColors.Blue);
            area.Border.Color = StatusColors.Blue;
        }
        if (_averageSeries.View is RadarLineSeriesView line)
        {
            line.Color = StatusColors.Orange;
            line.LineStyle.DashStyle = DashStyle.Dash;
        }
    }

    private void OnThemeChanged(object? sender, EventArgs e)
    {
        if (!IsDisposed) ApplyColors();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) UserLookAndFeel.Default.StyleChanged -= OnThemeChanged;
        base.Dispose(disposing);
    }

    public override async Task LoadDataAsync()
    {
        var focused = _pendingFocus ?? Selected?.SupplierId;
        _grid.DataSource = await Get<SupplierPerformanceService>().GetScorecardAsync(From);
        if (focused is not null) FocusSupplier(focused.Value);
        _pendingFocus = null;
        await ShowDetailAsync();
    }

    private async Task ShowDetailAsync()
    {
        var selected = Selected;
        _ordersGrid.DataSource = selected is null ? null : await Get<SupplierPerformanceService>().GetOrdersAsync(selected.SupplierId, From);

        _supplierSeries.Points.Clear();
        _averageSeries.Points.Clear();
        if (selected is null) return;

        var measured = Scores.Where(s => s.HasEnoughData).ToList();
        _supplierSeries.Name = selected.Supplier;
        foreach (var (axis, value) in Profile(selected))
            _supplierSeries.Points.Add(new SeriesPoint(axis, (double)value));
        if (measured.Count > 0)
        {
            foreach (var axis in Profile(selected).Select(p => p.Axis))
                _averageSeries.Points.Add(new SeriesPoint(axis, (double)measured.Average(s => Profile(s).First(p => p.Axis == axis).Value)));
        }
    }

    /// <summary>Radar eksenleri: hepsi "yüksek = iyi" olacak şekilde 0–100'e çevrilir.</summary>
    private static IEnumerable<(string Axis, decimal Value)> Profile(SupplierScore s)
    {
        yield return ("Zamanında teslim", s.OnTimeRate ?? 0);
        yield return ("Fiyat", Math.Clamp(75m - (s.PriceDeviationPercent ?? 0) * 2.5m, 0, 100));
        yield return ("Güvenilirlik", 100 - s.CancelRate);
        yield return ("Teklif kazanma", s.WinRate ?? 0);
        yield return ("Puan", (s.Score ?? 0) * 20);
    }

    protected override bool FocusEntity(int id)
    {
        if (_grid.DataSource is null) { _pendingFocus = id; return false; }
        return FocusSupplier(id);
    }

    private bool FocusSupplier(int id)
    {
        for (var h = 0; h < _view.DataRowCount; h++)
        {
            if (_view.GetRow(h) is SupplierScore s && s.SupplierId == id)
            {
                _view.FocusedRowHandle = h;
                return true;
            }
        }
        return false;
    }

    private async Task ApplyAsync()
    {
        var changes = Scores.Where(s => s.Score is not null && s.Score != s.CurrentRating).ToList();
        if (changes.Count == 0)
        {
            Messages.Info(FindForm(), "Tüm tedarikçi puanları hesaplanan değerlerle zaten aynı.");
            return;
        }

        var preview = string.Join("\n", changes.Take(8).Select(s => $"• {s.Supplier}: {s.CurrentRating:N1} → {s.Score:N1}"));
        if (changes.Count > 8) preview += $"\n• ... ve {changes.Count - 8} tedarikçi daha";
        if (!Messages.Confirm(FindForm(),
                $"{changes.Count} tedarikçinin puanı hesaplanan değerle güncellenecek:\n\n{preview}\n\n" +
                "Teklif karşılaştırmadaki puan kriteri bu değerleri kullanır. Devam edilsin mi?"))
            return;

        var updated = await Get<SupplierPerformanceService>().ApplyScoresAsync(From);
        await LoadDataAsync();
        Messages.Toast(FindForm(), $"{updated} tedarikçinin puanı güncellendi.", "Puanlar uygulandı");
    }
}
