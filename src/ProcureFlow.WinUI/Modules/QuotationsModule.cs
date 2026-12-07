using DevExpress.Utils;
using DevExpress.XtraCharts;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Repository;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using ProcureFlow.Business.Scoring;
using ProcureFlow.Business.Services;
using ProcureFlow.Entities.Enums;
using ProcureFlow.Entities.Requests;
using ProcureFlow.WinUI.Forms;
using ProcureFlow.WinUI.Infrastructure;

namespace ProcureFlow.WinUI.Modules;

/// <summary>Onaylı talepler için teklif toplama, puanlı karşılaştırma ve kazanan teklifi siparişe dönüştürme.</summary>
public class QuotationsModule : ModuleBase
{
    private sealed record StrategyOption(string Name, IQuotationScoringStrategy Strategy);

    private readonly GridControl _requestsGrid;
    private readonly GridView _requestsView;
    private readonly GridControl _comparisonGrid;
    private readonly GridView _comparisonView;
    private readonly ChartControl _chart = new() { Dock = DockStyle.Fill };
    private readonly LookUpEdit _strategy = new();
    private readonly LabelControl _summary = new();

    private readonly List<StrategyOption> _strategies = new()
    {
        new("Ağırlıklı (Fiyat %60, Teslim %25, Puan %15)", new WeightedScoringStrategy()),
        new("En Düşük Fiyat", new LowestPriceScoringStrategy()),
        new("Hızlı Teslimat Öncelikli", new FastestDeliveryScoringStrategy())
    };

    public QuotationsModule(IServiceProvider services) : base(services)
    {
        AddButton("Yeni Teklif Gir", Icons.Add, NewQuotationAsync, shortcut: Keys.Control | Keys.N, primary: true);
        AddButton("Teklifi Kabul Et ve Sipariş Oluştur", Icons.Approve, AcceptAsync);
        AddButton("Teklifi Reddet", Icons.Reject, RejectAsync);
        AddButton("Yapay Zeka Yorumu", Icons.Ai, ExplainWithAiAsync, showOverlay: false);
        AddButton("Teklif Ekleri", Icons.Attach,
            () => SelectedQuotation is { } q ? ShowAttachmentsAsync("Quotation", q.Quotation.Id, $"{q.Quotation.DocumentNo} · {q.Quotation.Supplier?.CompanyName}") : Task.CompletedTask,
            "Seçili teklifin tedarikçiden gelen PDF'ini veya diğer belgelerini ekler ya da açar.", showOverlay: false);
        AddButton("Karşılaştırma Raporu", Icons.Print, PrintComparisonAsync, "Teklif karşılaştırmasını karar gerekçesi olarak yazdırılabilir rapora dönüştürür.", showOverlay: false, shortcut: Keys.Control | Keys.P);
        AddToolbarSeparator();
        AddButton("Yenile", Icons.Refresh, LoadDataAsync, shortcut: Keys.F5);

        _strategy.Properties.DataSource = _strategies;
        _strategy.Properties.ValueMember = nameof(StrategyOption.Name);
        _strategy.Properties.DisplayMember = nameof(StrategyOption.Name);
        _strategy.Properties.Columns.Add(new DevExpress.XtraEditors.Controls.LookUpColumnInfo(nameof(StrategyOption.Name)));
        _strategy.Properties.ShowHeader = false;
        _strategy.Properties.ShowFooter = false;
        _strategy.EditValue = _strategies[0].Name;
        _strategy.Width = 300;
        _strategy.EditValueChanged += async (_, _) => await RunAsync(LoadComparisonAsync);
        AddToolbarSeparator();
        AddToolbarControl(new LabelControl { Text = "Değerlendirme yöntemi:", Padding = new Padding(0, 4, 0, 0) });
        AddToolbarControl(_strategy);

        (_requestsGrid, _requestsView) = GridSetup.CreateReadOnlyGrid(showFindPanel: false, emptyText: "Teklif bekleyen onaylı talep yok.");
        _requestsView.Text(nameof(PurchaseRequest.RequestNo), "Talep No", 100);
        _requestsView.Text(nameof(PurchaseRequest.Title), "Başlık", 200);
        _requestsView.Text("Department.Name", "Departman", 120);
        _requestsView.Text(nameof(PurchaseRequest.Status), "Durum", 120);
        _requestsView.ColorizeStatusColumn(nameof(PurchaseRequest.Status));
        _requestsView.FocusedRowObjectChanged += async (_, _) => await RunAsync(LoadComparisonAsync);

        (_comparisonGrid, _comparisonView) = GridSetup.CreateReadOnlyGrid(showFindPanel: false, emptyText: "Bu talep için henüz teklif girilmedi. \"Yeni Teklif Gir\" ile ekleyin.");
        ConfigureComparisonGrid();

        _summary.Dock = DockStyle.Top;
        // Dikey otomatik boyut Padding ile birlikte ikinci satırı kesiyordu; bu yüzden Padding kullanılmaz.
        _summary.AutoSizeMode = LabelAutoSizeMode.Vertical;
        _summary.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
        _summary.Padding = Padding.Empty;
        _summary.Appearance.Font = new Font("Segoe UI", 10f);

        _chart.Legend.Visibility = DefaultBoolean.True;
        _chart.Legend.AlignmentHorizontal = LegendAlignmentHorizontal.Center;
        _chart.Legend.AlignmentVertical = LegendAlignmentVertical.BottomOutside;
        _chart.Legend.Direction = LegendDirection.LeftToRight;
        _chart.Titles.Add(new ChartTitle { Text = "Skor Bileşenleri (ağırlıklı katkı)" });

        var left = new GroupControl { Text = "Teklif Bekleyen Talepler", Dock = DockStyle.Fill };
        left.Controls.Add(_requestsGrid);

        var comparisonGroup = new GroupControl { Text = "Teklif Karşılaştırma", Dock = DockStyle.Fill };
        comparisonGroup.Controls.Add(_comparisonGrid);
        comparisonGroup.Controls.Add(_summary.WithMargin(new Padding(10, 8, 10, 6)));

        var rightSplit = new SplitContainerControl { Dock = DockStyle.Fill, Horizontal = false }.UseRatio(0.42);
        rightSplit.Panel1.Controls.Add(comparisonGroup);
        rightSplit.Panel2.Controls.Add(_chart);

        var mainSplit = new SplitContainerControl { Dock = DockStyle.Fill }.UseRatio(0.3);
        mainSplit.Panel1.Controls.Add(left);
        mainSplit.Panel2.Controls.Add(rightSplit);

        Controls.Add(mainSplit);
        mainSplit.BringToFront();
    }

    public override string Caption => "Teklif Karşılaştırma";
    public override string Description => "Tedarikçi tekliflerini puanlayın, en uygun teklifi tek tıkla siparişe dönüştürün.";
    public override string IconKey => Icons.Quotation;

    private PurchaseRequest? SelectedRequest => _requestsView.Focused<PurchaseRequest>();
    protected override bool FocusEntity(int id) => _requestsView.FocusEntity<PurchaseRequest>(id);
    private QuotationComparison? SelectedQuotation => _comparisonView.Focused<QuotationComparison>();
    private IQuotationScoringStrategy Strategy => _strategies.First(s => s.Name == (string)_strategy.EditValue).Strategy;

    private void ConfigureComparisonGrid()
    {
        var v = _comparisonView;
        v.Text(nameof(QuotationComparison.SupplierName), "Tedarikçi", 200);
        v.Text("Quotation.DocumentNo", "Teklif No", 100);
        v.Money(nameof(QuotationComparison.GrandTotal), "Toplam (₺)", width: 120);
        v.Number(nameof(QuotationComparison.DeliveryDays), "Teslim (gün)", "n0", 80);

        var rating = v.Columns.AddVisible(nameof(QuotationComparison.SupplierRating), "Tedarikçi Puanı");
        var ratingEdit = new RepositoryItemRatingControl { ItemCount = 5 };
        ratingEdit.FillPrecision = DevExpress.XtraEditors.RatingItemFillPrecision.Half;
        rating.ColumnEdit = ratingEdit;
        rating.Width = 100;

        v.Number(nameof(QuotationComparison.PriceScore), "Fiyat Puanı", "n1", 80);
        v.Number(nameof(QuotationComparison.DeliveryScore), "Teslim Puanı", "n1", 80);
        v.Number(nameof(QuotationComparison.RatingScore), "Güven Puanı", "n1", 80);

        var total = v.Columns.AddVisible(nameof(QuotationComparison.TotalScore), "Toplam Skor");
        total.ColumnEdit = new RepositoryItemProgressBar { Minimum = 0, Maximum = 100, ShowTitle = true, PercentView = false };
        total.Width = 140;

        v.RowStyle += (_, e) =>
        {
            if (e.RowHandle < 0 || v.GetRow(e.RowHandle) is not QuotationComparison c) return;
            if (c.IsRecommended)
            {
                e.Appearance.FontStyleDelta = FontStyle.Bold;
                e.Appearance.ForeColor = StatusColors.Green;
            }
        };
    }

    public override async Task LoadDataAsync()
    {
        var focusedId = SelectedRequest?.Id;
        var requests = (await Get<PurchaseRequestService>().GetListAsync())
            .Where(r => r.Status is RequestStatus.Onaylandi or RequestStatus.TeklifAsamasinda)
            .ToList();
        _requestsGrid.DataSource = requests;

        if (focusedId is not null)
            for (var h = 0; h < _requestsView.DataRowCount; h++)
                if (_requestsView.GetRow(h) is PurchaseRequest r && r.Id == focusedId) { _requestsView.FocusedRowHandle = h; break; }

        await LoadComparisonAsync();
    }

    private async Task LoadComparisonAsync()
    {
        if (SelectedRequest is not { } request)
        {
            _comparisonGrid.DataSource = null;
            _chart.Series.Clear();
            _summary.Text = "Teklif bekleyen onaylı talep yok.";
            return;
        }

        var strategy = Strategy;
        var rows = await Get<QuotationService>().CompareAsync(request.Id, strategy);
        _comparisonGrid.DataSource = rows;
        _comparisonView.FocusedRowHandle = 0;

        if (rows.Count == 0)
        {
            _summary.Text = $"{request.RequestNo} için henüz değerlendirilebilir teklif yok. \"Yeni Teklif Gir\" ile tedarikçi tekliflerini ekleyin.";
            _chart.Series.Clear();
            return;
        }

        var best = rows[0];
        var cheapest = rows.MinBy(r => r.GrandTotal)!;
        _summary.Text = $"Önerilen: {best.SupplierName}  •  {best.GrandTotal:N2} ₺, {best.DeliveryDays} gün, skor {best.TotalScore:N1}" +
                        (cheapest != best
                            ? $"\nEn ucuz teklif {cheapest.SupplierName} ({cheapest.GrandTotal:N2} ₺); fark {best.GrandTotal - cheapest.GrandTotal:N2} ₺."
                            : "\nÖnerilen teklif aynı zamanda en ucuz teklif.");

        BuildScoreChart(rows, strategy);
    }

    private void BuildScoreChart(IReadOnlyList<QuotationComparison> rows, IQuotationScoringStrategy strategy)
    {
        _chart.Series.Clear();
        if (strategy is not WeightedScoringStrategy w) return;

        Series Part(string name, Func<QuotationComparison, double> value)
        {
            var s = new Series(name, ViewType.StackedBar);
            foreach (var r in rows) s.Points.Add(new SeriesPoint(r.SupplierName, Math.Round(value(r), 1)));
            s.LabelsVisibility = DefaultBoolean.True;
            s.Label.TextPattern = "{V:n1}";
            return s;
        }

        _chart.Series.AddRange(new[]
        {
            Part("Fiyat", r => r.PriceScore * w.PriceWeight),
            Part("Teslim süresi", r => r.DeliveryScore * w.DeliveryWeight),
            Part("Tedarikçi puanı", r => r.RatingScore * w.RatingWeight)
        });

        if (_chart.Diagram is XYDiagram diagram)
        {
            diagram.Rotated = true;
            diagram.AxisY.WholeRange.AutoSideMargins = false;
            diagram.AxisY.WholeRange.SideMarginsValue = 0;
            diagram.AxisY.WholeRange.SetMinMaxValues(0, 100);
            diagram.AxisY.VisualRange.AutoSideMargins = false;
            diagram.AxisY.VisualRange.SideMarginsValue = 0;
        }
    }

    private Task ExplainWithAiAsync()
    {
        if (SelectedRequest is not { } r || _comparisonView.DataRowCount == 0)
        {
            Messages.Warning(FindForm(), "Yorumlanacak teklif yok. Önce teklifleri girilmiş bir talep seçin.");
            return Task.CompletedTask;
        }

        var strategy = Strategy;
        return ShowAiResultAsync($"Yapay Zeka Teklif Yorumu - {r.RequestNo}",
            (ai, ct) => ai.ExplainQuotationComparisonAsync(r.Id, strategy, ct));
    }

    private async Task PrintComparisonAsync()
    {
        if (SelectedRequest is not { } r) { Messages.Info(FindForm(), "Önce listeden bir talep seçin."); return; }
        var rows = await Get<QuotationService>().CompareAsync(r.Id, Strategy);
        if (rows.Count == 0) { Messages.Info(FindForm(), "Bu talep için henüz karşılaştırılacak teklif yok."); return; }
        var request = await Get<PurchaseRequestService>().GetDetailAsync(r.Id);
        Reports.ReportViewer.ShowPreview(new Reports.QuotationComparisonReport(request, rows, (string)_strategy.EditValue));
    }

    private async Task NewQuotationAsync()
    {
        if (SelectedRequest is not { } r)
        {
            Messages.Warning(FindForm(), "Önce soldan bir talep seçin.");
            return;
        }

        var request = await Get<PurchaseRequestService>().GetDetailAsync(r.Id);
        var categoryIds = request.Items.Select(i => i.Product.CategoryId).ToHashSet();
        var suppliers = (await Get<SupplierService>().GetAllAsync())
            .Where(s => s.IsActive && s.Categories.Any(c => categoryIds.Contains(c.Id)))
            .ToList();

        if (suppliers.Count == 0)
        {
            Messages.Warning(FindForm(), "Bu talepteki ürün kategorilerinde kayıtlı aktif tedarikçi yok.");
            return;
        }

        using var form = new QuotationEditForm(Get<QuotationService>(), request, suppliers);
        if (form.ShowDialog(FindForm()) == DialogResult.OK)
            await LoadDataAsync();
    }

    private async Task AcceptAsync()
    {
        if (SelectedQuotation is not { } q) return;
        if (!Messages.Confirm(FindForm(),
                $"{q.SupplierName} firmasının {q.Quotation.DocumentNo} numaralı teklifi kabul edilsin mi?\n\n" +
                $"Tutar: {q.GrandTotal:N2} ₺ • Teslim: {q.DeliveryDays} gün\n\n" +
                "Bu talebe ait diğer teklifler otomatik olarak reddedilecek ve sipariş oluşturulacak."))
            return;

        var order = await Get<QuotationService>().AcceptAsync(q.Quotation.Id);
        await LoadDataAsync();

        if (Messages.Confirm(FindForm(), $"{order.DocumentNo} numaralı sipariş oluşturuldu.\n\nSiparişler ekranına gitmek ister misiniz?"))
            RequestOpen<PurchaseOrdersModule>();
    }

    private async Task RejectAsync()
    {
        if (SelectedQuotation is not { } q) return;
        if (!Messages.Confirm(FindForm(), $"{q.SupplierName} teklifi reddedilsin mi?")) return;
        await Get<QuotationService>().RejectAsync(q.Quotation.Id);
        await LoadComparisonAsync();
    }
}
