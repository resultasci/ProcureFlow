using DevExpress.Utils;
using DevExpress.XtraCharts;
using DevExpress.XtraEditors.Repository;
using ProcureFlow.Business.Services;
using ProcureFlow.WinUI.Infrastructure;

namespace ProcureFlow.WinUI.Modules;

public class DashboardModule : ModuleBase
{
    private readonly KpiTile _pending = new("Onay bekleyen talep", () => StatusColors.Orange, Icons.Request);
    private readonly KpiTile _openOrders = new("Açık sipariş", () => StatusColors.Blue, Icons.Order);
    private readonly KpiTile _monthSpend = new("Bu ay harcama", () => StatusColors.Green, Icons.Invoice);
    private readonly KpiTile _yearSpend = new("Bu yıl harcama", () => StatusColors.Teal, Icons.Money);
    private readonly KpiTile _overdue = new("Vadesi geçen fatura", () => StatusColors.Red, Icons.Unpaid);
    private readonly KpiTile _criticalStock = new("Kritik stok", () => StatusColors.Purple, Icons.Warning);

    private readonly ChartControl _monthlyChart = new() { Dock = DockStyle.Fill };
    private readonly ChartControl _categoryChart = new() { Dock = DockStyle.Fill };
    private readonly ChartControl _supplierChart = new() { Dock = DockStyle.Fill };
    private readonly DevExpress.XtraGrid.GridControl _budgetGrid;
    private readonly DevExpress.XtraGrid.Views.Grid.GridView _budgetView;

    public DashboardModule(IServiceProvider services) : base(services)
    {
        (_budgetGrid, _budgetView) = GridSetup.CreateReadOnlyGrid(showFindPanel: false);
        BuildUi();
    }

    public override string Caption => "Gösterge Paneli";
    public override string IconKey => Icons.Dashboard;
    public override string Description => "Satın alma sürecinin anlık özeti; kartlara tıklayarak ilgili ekrana geçebilirsiniz.";

    private void BuildUi()
    {
        AddButton("Yenile", Icons.Refresh, LoadDataAsync, shortcut: Keys.F5);
        AddToolbarSeparator();
        AddButton("Yapay Zeka Yönetici Özeti", Icons.Ai,
            () => ShowAiResultAsync("Yapay Zeka Yönetici Özeti", (ai, ct) => ai.SummarizeDashboardAsync(ct)), showOverlay: false);

        var tiles = new TableLayoutPanel { Dock = DockStyle.Top, Height = 138, ColumnCount = 6, RowCount = 1 };
        for (var i = 0; i < 6; i++) tiles.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 6));
        tiles.Controls.AddRange(new Control[] { _pending, _openOrders, _monthSpend, _yearSpend, _overdue, _criticalStock });

        _pending.Clicked += RequestOpen<PurchaseRequestsModule>;
        _openOrders.Clicked += RequestOpen<PurchaseOrdersModule>;
        _overdue.Clicked += RequestOpen<InvoicesModule>;
        _criticalStock.Clicked += RequestOpen<ProductsModule>;

        var charts = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, Padding = new Padding(0, 6, 0, 0) };
        charts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        charts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
        charts.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        charts.RowStyles.Add(new RowStyle(SizeType.Percent, 50));

        ConfigureMonthlyChart();
        ConfigureCategoryChart();
        ConfigureSupplierChart();
        ConfigureBudgetGrid();

        charts.Controls.Add(_monthlyChart, 0, 0);
        charts.Controls.Add(_categoryChart, 1, 0);
        charts.Controls.Add(_supplierChart, 0, 1);
        charts.Controls.Add(WithTitle(_budgetGrid, "Departman Bütçe Kullanımı (bu yıl)"), 1, 1);

        Controls.Add(charts);
        Controls.Add(tiles);
        charts.BringToFront();
    }

    private static Control WithTitle(Control content, string title)
    {
        var group = new DevExpress.XtraEditors.GroupControl { Text = title, Dock = DockStyle.Fill, Margin = new Padding(4) };
        group.Controls.Add(content);
        return group;
    }

    private void ConfigureMonthlyChart()
    {
        var series = new Series("Harcama", ViewType.Bar)
        {
            ArgumentDataMember = nameof(MonthlySpend.Label),
            LabelsVisibility = DefaultBoolean.True
        };
        series.ValueDataMembers.AddRange(nameof(MonthlySpend.Amount));
        series.Label.TextPattern = "{V:n0}";
        _monthlyChart.Series.Add(series);
        _monthlyChart.Titles.Add(new ChartTitle { Text = "Aylık Harcama (TL, KDV dahil)" });
        _monthlyChart.Legend.Visibility = DefaultBoolean.False;
        _monthlyChart.Margin = new Padding(4);
        if (_monthlyChart.Diagram is XYDiagram diagram)
            diagram.AxisY.Label.TextPattern = "{V:n0}";
    }

    private void ConfigureCategoryChart()
    {
        var series = new Series("Kategori", ViewType.Doughnut)
        {
            ArgumentDataMember = nameof(CategorySpend.Category),
            LabelsVisibility = DefaultBoolean.True
        };
        series.ValueDataMembers.AddRange(nameof(CategorySpend.Amount));
        series.Label.TextPattern = "{VP:p0}";
        series.LegendTextPattern = "{A}";
        _categoryChart.Series.Add(series);
        _categoryChart.Titles.Add(new ChartTitle { Text = "Kategoriye Göre Harcama" });
        _categoryChart.Legend.AlignmentHorizontal = LegendAlignmentHorizontal.Right;
        _categoryChart.Margin = new Padding(4);
    }

    private void ConfigureSupplierChart()
    {
        var series = new Series("Tedarikçi", ViewType.Bar)
        {
            ArgumentDataMember = nameof(SupplierSpend.Supplier),
            LabelsVisibility = DefaultBoolean.True
        };
        series.ValueDataMembers.AddRange(nameof(SupplierSpend.Amount));
        series.Label.TextPattern = "{V:n0} TL";
        _supplierChart.Series.Add(series);
        _supplierChart.Titles.Add(new ChartTitle { Text = "En Çok Alım Yapılan Tedarikçiler" });
        _supplierChart.Legend.Visibility = DefaultBoolean.False;
        _supplierChart.Margin = new Padding(4);
        if (_supplierChart.Diagram is XYDiagram diagram)
        {
            diagram.Rotated = true;
            diagram.AxisX.Reverse = true;
            diagram.AxisY.Label.TextPattern = "{V:n0}";
        }
    }

    private void ConfigureBudgetGrid()
    {
        _budgetView.Text(nameof(DepartmentBudgetUsage.Department), "Departman", 140);
        _budgetView.Money(nameof(DepartmentBudgetUsage.Budget), "Bütçe");
        _budgetView.Money(nameof(DepartmentBudgetUsage.Committed), "Kullanılan");

        var usage = _budgetView.Columns.AddVisible(nameof(DepartmentBudgetUsage.UsagePercent), "Kullanım");
        usage.ColumnEdit = new RepositoryItemProgressBar { ShowTitle = true, Minimum = 0, Maximum = 100, PercentView = false };
        usage.Width = 130;
    }

    public override async Task LoadDataAsync()
    {
        var dashboard = Get<DashboardService>();

        var summary = await dashboard.GetSummaryAsync();
        var monthly = await dashboard.GetMonthlySpendAsync(6);
        var previousMonth = monthly.Count >= 2 ? monthly[^2].Amount : 0m;

        _pending.SetValue(summary.PendingApprovals.ToString(), "Talepler ekranına git →",
            summary.PendingApprovals > 0 ? () => StatusColors.Orange : null);
        _openOrders.SetValue(summary.OpenOrders.ToString(), "Teslimat bekleyen siparişler →");
        _monthSpend.SetValue($"{summary.MonthSpend:N0} ₺",
            previousMonth > 0 ? $"Geçen ay {previousMonth:N0} ₺" : DateTime.Today.ToString("MMMM yyyy"));
        _yearSpend.SetValue($"{summary.YearSpend:N0} ₺", $"{DateTime.Today.Year} toplamı");
        _overdue.SetValue(summary.OverdueInvoiceCount.ToString(), $"{summary.OverdueAmount:N0} ₺ gecikmiş borç",
            summary.OverdueInvoiceCount > 0 ? () => StatusColors.Red : null);
        _criticalStock.SetValue(summary.CriticalStockCount.ToString(), "Minimum seviyenin altında",
            summary.CriticalStockCount > 0 ? () => StatusColors.Purple : null);

        _monthlyChart.DataSource = monthly;
        _categoryChart.DataSource = await dashboard.GetSpendByCategoryAsync();
        _supplierChart.DataSource = await dashboard.GetTopSuppliersAsync(5);
        _budgetGrid.DataSource = await dashboard.GetDepartmentBudgetsAsync();
    }
}
