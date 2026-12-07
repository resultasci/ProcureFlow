using DevExpress.LookAndFeel;
using DevExpress.Utils;
using DevExpress.XtraCharts;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Repository;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using ProcureFlow.Business.Common;
using ProcureFlow.Business.Services;
using ProcureFlow.Entities.Enums;
using ProcureFlow.WinUI.Infrastructure;

namespace ProcureFlow.WinUI.Modules;

/// <summary>
/// Departman bütçeleri: yıllık bütçe, onaylı taahhüt, onay bekleyen talepler, kalan tutar, kullanım oranı
/// ve bugünkü hızla yıl sonu tahmini. Seçili departmanın ay ay birikimli harcaması bütçe çizgisiyle karşılaştırılır.
/// </summary>
public class BudgetModule : ModuleBase
{
    private readonly GridControl _grid;
    private readonly GridView _view;
    private readonly ComboBoxEdit _year = new();
    private readonly SimpleButton? _edit;
    private readonly ChartControl _distribution = new() { Dock = DockStyle.Fill };
    private readonly ChartControl _burnUp = new() { Dock = DockStyle.Fill };
    private readonly Series _committedSeries = new("Onaylı taahhüt", ViewType.StackedBar);
    private readonly Series _pendingSeries = new("Onay bekleyen", ViewType.StackedBar);
    private readonly Series _freeSeries = new("Kalan", ViewType.StackedBar);
    private readonly Series _monthlySeries = new("Aylık taahhüt", ViewType.Bar);
    private readonly Series _cumulativeSeries = new("Birikimli", ViewType.Line);
    private readonly ConstantLine _budgetLine = new("Yıllık bütçe");
    private int? _pendingFocus;

    public BudgetModule(IServiceProvider services) : base(services)
    {
        var isAdmin = Session.IsInRole(UserRole.Yonetici);
        if (isAdmin)
            _edit = AddButton("Bütçeyi Düzenle", Icons.Edit, EditBudgetAsync, "Seçili departmanın yıllık bütçesini değiştirir.", shortcut: Keys.F2);
        AddButton("Yenile", Icons.Refresh, LoadDataAsync, shortcut: Keys.F5);
        AddButton("Excel'e Aktar", Icons.Excel, () => { _grid!.ExportToExcel(FindForm()!, "Butce"); return Task.CompletedTask; });
        AddToolbarSeparator();

        var thisYear = Get<IDateTimeProvider>().Today.Year;
        _year.Properties.TextEditStyle = DevExpress.XtraEditors.Controls.TextEditStyles.DisableTextEditor;
        _year.Properties.Items.AddRange(new object[] { thisYear, thisYear - 1, thisYear - 2 });
        _year.SelectedIndex = 0;
        _year.Width = 110;
        _year.SelectedIndexChanged += async (_, _) => await RunAsync(LoadDataAsync);
        AddToolbarControl(_year);

        (_grid, _view) = GridSetup.CreateReadOnlyGrid(showFindPanel: false, emptyText: "Gösterilecek departman bütçesi yok.");
        ConfigureGrid();
        ConfigureCharts();

        var split = new SplitContainerControl { Dock = DockStyle.Fill, Horizontal = false }.UseRatio(0.42);
        split.Panel1.Controls.Add(_grid);
        var charts = new SplitContainerControl { Dock = DockStyle.Fill }.UseRatio(0.5);
        charts.Panel1.Controls.Add(_distribution);
        charts.Panel2.Controls.Add(_burnUp);
        split.Panel2.Controls.Add(charts);
        Controls.Add(split);
        split.BringToFront();

        if (isAdmin) _view.DoubleClick += async (_, _) => await RunAsync(EditBudgetAsync);
        _view.FocusedRowObjectChanged += async (_, _) => await RunAsync(LoadMonthlyAsync, showOverlay: false);
        UserLookAndFeel.Default.StyleChanged += OnThemeChanged;
    }

    public override string Caption => "Bütçe Yönetimi";
    public override string Description => "Departman bütçeleri, kullanım oranları, aşım uyarıları ve yıl sonu tahmini.";
    public override string IconKey => Icons.Budget;

    private int Year => _year.SelectedItem is int y ? y : Get<IDateTimeProvider>().Today.Year;
    private DepartmentBudgetReport? Selected => _view.GetFocusedRow() as DepartmentBudgetReport;

    private void ConfigureGrid()
    {
        _view.Text(nameof(DepartmentBudgetReport.Department), "Departman", 200);
        _view.Money(nameof(DepartmentBudgetReport.Budget), "Yıllık Bütçe (₺)", sum: true, width: 130);
        _view.Money(nameof(DepartmentBudgetReport.Committed), "Onaylı Taahhüt (₺)", sum: true, width: 140);
        _view.Money(nameof(DepartmentBudgetReport.Pending), "Onay Bekleyen (₺)", sum: true, width: 135);
        _view.Money(nameof(DepartmentBudgetReport.Remaining), "Kalan (₺)", sum: true, width: 130);

        // Kullanım çubuğu (CustomDrawCell ile çizilir): %100'ü aşanlarda çubuk doludur, yazı gerçek oranı gösterir.
        var usage = _view.Number(nameof(DepartmentBudgetReport.UsagePercent), "Kullanım %", "n1", 180);

        _view.Number(nameof(DepartmentBudgetReport.ForecastPercent), "Yıl Sonu Tahmini %", "n0", 130);
        _view.Text(nameof(DepartmentBudgetReport.LevelText), "Durum", 90);

        _view.RowCellStyle += (_, e) =>
        {
            if (_view.GetRow(e.RowHandle) is not DepartmentBudgetReport r) return;
            if (e.Column.FieldName == nameof(DepartmentBudgetReport.LevelText) || e.Column == usage)
            {
                e.Appearance.ForeColor = LevelColor(r.Level);
                e.Appearance.FontStyleDelta = FontStyle.Bold;
            }
            else if (e.Column.FieldName == nameof(DepartmentBudgetReport.Remaining) && r.Remaining < 0)
                e.Appearance.ForeColor = StatusColors.Red;
            else if (e.Column.FieldName == nameof(DepartmentBudgetReport.ForecastPercent) && r.ForecastPercent >= 100)
                e.Appearance.ForeColor = StatusColors.Orange;
        };
        _view.CustomDrawCell += (_, e) =>
        {
            // Çubuğun dolgu rengini duruma göre boya (kırmızı: aşım, turuncu: uyarı).
            if (e.Column != usage || _view.GetRow(e.RowHandle) is not DepartmentBudgetReport r) return;
            var bounds = Rectangle.Inflate(e.Bounds, -6, -7);
            e.Cache.FillRectangle(Color.FromArgb(StatusColors.IsDark ? 60 : 35, LevelColor(r.Level)), bounds);
            var filled = bounds with { Width = (int)(bounds.Width * Math.Min(1m, r.UsagePercent / 100m)) };
            e.Cache.FillRectangle(LevelColor(r.Level), filled);
            var text = $"%{r.UsagePercent:N1}";
            e.Appearance.ForeColor = StatusColors.IsDark || r.UsagePercent > 55 ? Color.White : Color.Black;
            e.Appearance.FontStyleDelta = FontStyle.Bold;
            e.Appearance.TextOptions.HAlignment = HorzAlignment.Center;
            e.Appearance.TextOptions.VAlignment = VertAlignment.Center;
            e.Appearance.DrawString(e.Cache, text, bounds);
            e.Handled = true;
        };
    }

    private static Color LevelColor(BudgetLevel level) => level switch
    {
        BudgetLevel.Exceeded => StatusColors.Red,
        BudgetLevel.Warning => StatusColors.Orange,
        _ => StatusColors.Green
    };

    private void ConfigureCharts()
    {
        foreach (var s in new[] { _committedSeries, _pendingSeries, _freeSeries })
        {
            s.ArgumentDataMember = nameof(DepartmentBudgetReport.Department);
            s.LabelsVisibility = DefaultBoolean.False;
            _distribution.Series.Add(s);
        }
        _committedSeries.ValueDataMembers.AddRange(nameof(DepartmentBudgetReport.Committed));
        _pendingSeries.ValueDataMembers.AddRange(nameof(DepartmentBudgetReport.Pending));
        _freeSeries.ValueDataMembers.AddRange(nameof(DepartmentBudgetReport.Free));
        _distribution.Titles.Add(new ChartTitle { Text = "Departman Bütçe Dağılımı (₺)" });
        _distribution.Legend.AlignmentHorizontal = LegendAlignmentHorizontal.Center;
        _distribution.Legend.AlignmentVertical = LegendAlignmentVertical.BottomOutside;
        _distribution.Legend.Direction = LegendDirection.LeftToRight;
        if (_distribution.Diagram is XYDiagram d1)
        {
            d1.Rotated = true;
            d1.AxisX.Reverse = true;
            d1.AxisY.Label.TextPattern = "{V:n0}";
        }

        _monthlySeries.ArgumentDataMember = nameof(MonthlyBudgetUse.Label);
        _monthlySeries.ValueDataMembers.AddRange(nameof(MonthlyBudgetUse.Amount));
        _cumulativeSeries.ArgumentDataMember = nameof(MonthlyBudgetUse.Label);
        _cumulativeSeries.ValueDataMembers.AddRange(nameof(MonthlyBudgetUse.Cumulative));
        _cumulativeSeries.LabelsVisibility = DefaultBoolean.False;
        if (_cumulativeSeries.View is LineSeriesView line)
        {
            line.MarkerVisibility = DefaultBoolean.True;
            line.LineStyle.Thickness = 3;
        }
        _burnUp.Series.AddRange(new[] { _monthlySeries, _cumulativeSeries });
        _burnUp.Titles.Add(new ChartTitle { Text = "Birikimli Harcama ve Bütçe" });
        _burnUp.Legend.AlignmentHorizontal = LegendAlignmentHorizontal.Center;
        _burnUp.Legend.AlignmentVertical = LegendAlignmentVertical.BottomOutside;
        _burnUp.Legend.Direction = LegendDirection.LeftToRight;
        if (_burnUp.Diagram is XYDiagram d2)
        {
            d2.AxisY.Label.TextPattern = "{V:n0}";
            _budgetLine.LineStyle.DashStyle = DashStyle.Dash;
            _budgetLine.LineStyle.Thickness = 2;
            _budgetLine.ShowInLegend = true;
            _budgetLine.Title.Alignment = ConstantLineTitleAlignment.Far;
            d2.AxisY.ConstantLines.Add(_budgetLine);
        }
        ApplyColors();
    }

    private void ApplyColors()
    {
        ((BarSeriesView)_committedSeries.View).Color = StatusColors.Blue;
        ((BarSeriesView)_pendingSeries.View).Color = StatusColors.Orange;
        ((BarSeriesView)_freeSeries.View).Color = Color.FromArgb(StatusColors.IsDark ? 90 : 70, StatusColors.Gray);
        ((BarSeriesView)_monthlySeries.View).Color = Color.FromArgb(StatusColors.IsDark ? 150 : 120, StatusColors.Blue);
        ((LineSeriesView)_cumulativeSeries.View).Color = StatusColors.Teal;
        _budgetLine.Color = StatusColors.Red;
        _budgetLine.Title.TextColor = StatusColors.Red;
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
        var focused = _pendingFocus ?? Selected?.DepartmentId;
        var report = await Get<BudgetService>().GetReportAsync(Year);
        _grid.DataSource = report;
        _distribution.DataSource = report;
        if (focused is not null) FocusDepartment(focused.Value);
        _pendingFocus = null;
        await LoadMonthlyAsync();
    }

    private async Task LoadMonthlyAsync()
    {
        var selected = Selected;
        var monthly = await Get<BudgetService>().GetMonthlyAsync(Year, selected?.DepartmentId);
        _burnUp.DataSource = monthly;
        var budget = selected?.Budget ?? (_grid.DataSource as List<DepartmentBudgetReport>)?.Sum(r => r.Budget) ?? 0;
        _budgetLine.AxisValue = budget;
        _budgetLine.Title.Text = $"Yıllık bütçe: {budget:N0} ₺";
        _burnUp.Titles[0].Text = selected is null
            ? "Birikimli Harcama ve Bütçe (tüm departmanlar)"
            : $"{selected.Department}: Birikimli Harcama ve Bütçe";

        // Bütçe çizgisi her zaman görünsün diye eksen üst sınırını ona göre aç.
        if (_burnUp.Diagram is XYDiagram d)
        {
            var max = Math.Max((double)budget, (double)(monthly.LastOrDefault()?.Cumulative ?? 0));
            d.AxisY.WholeRange.Auto = false;
            d.AxisY.WholeRange.SetMinMaxValues(0, max * 1.1);
            d.AxisY.VisualRange.SetMinMaxValues(0, max * 1.1);
        }
    }

    protected override bool FocusEntity(int id)
    {
        if (_grid.DataSource is null) { _pendingFocus = id; return false; }
        return FocusDepartment(id);
    }

    private bool FocusDepartment(int departmentId)
    {
        for (var h = 0; h < _view.DataRowCount; h++)
        {
            if (_view.GetRow(h) is DepartmentBudgetReport r && r.DepartmentId == departmentId)
            {
                _view.FocusedRowHandle = h;
                return true;
            }
        }
        return false;
    }

    private async Task EditBudgetAsync()
    {
        if (Selected is not { } r || _edit is null) return;
        var text = XtraInputBox.Show(FindForm(), $"{r.Department} için {Year} yıllık bütçesi (₺):", "Bütçeyi Düzenle", r.Budget.ToString("N0"));
        if (text is null) return;
        if (!decimal.TryParse(text.Replace(" ", string.Empty), System.Globalization.NumberStyles.Number, new System.Globalization.CultureInfo("tr-TR"), out var amount))
        {
            Messages.Warning(FindForm(), "Geçerli bir tutar yazın (ör. 250.000).");
            return;
        }
        if (amount < r.Committed && !Messages.Confirm(FindForm(),
                $"Yeni bütçe ({amount:N0} ₺), onaylanmış taahhüdün ({r.Committed:N0} ₺) altında. Departman bütçe aşımına düşecek. Devam edilsin mi?"))
            return;

        await Get<BudgetService>().UpdateAnnualBudgetAsync(r.DepartmentId, amount);
        _pendingFocus = r.DepartmentId;
        await LoadDataAsync();
        Messages.Toast(FindForm(), $"{r.Department} bütçesi {amount:N0} ₺ olarak güncellendi.", "Bütçe güncellendi");
    }
}
