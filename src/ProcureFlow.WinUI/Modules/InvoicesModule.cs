using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using ProcureFlow.Business.Services;
using ProcureFlow.Entities.Documents;
using ProcureFlow.Entities.Enums;
using ProcureFlow.WinUI.Infrastructure;

namespace ProcureFlow.WinUI.Modules;

public class InvoicesModule : ModuleBase
{
    private readonly GridControl _grid;
    private readonly GridView _view;
    private readonly GridControl _itemsGrid;
    private readonly GridView _itemsView;
    private readonly CheckEdit _onlyUnpaid = new() { Text = "Yalnızca ödenmemiş faturalar" };
    private readonly SimpleButton _pay;
    private readonly SimpleButton _print;

    public InvoicesModule(IServiceProvider services) : base(services)
    {
        _pay = AddButton("Ödeme Gir", Icons.Payment, PayAsync);
        AddButton("Ekler", Icons.Attach, () => Selected is { } r ? ShowAttachmentsAsync("Invoice", r.Id, r.DocumentNo) : Task.CompletedTask,
            "Seçili belgeye teklif, fatura, irsaliye gibi dosyalar ekler ya da eklenmiş dosyaları açar.", showOverlay: false);
        AddButton("Geçmiş", Icons.History, () => Selected is { } r ? ShowHistoryAsync("Invoice", r.Id, r.DocumentNo) : Task.CompletedTask,
            "Seçili faturada kimin ne zaman neyi değiştirdiğini (ödemeler dahil) gösterir.", showOverlay: false);
        _print = AddButton("Fatura Dökümü", Icons.Print, PrintAsync, "Faturayı ödeme durumuyla birlikte yazdırılabilir döküm olarak açar.", showOverlay: false, shortcut: Keys.Control | Keys.P);
        AddToolbarSeparator();
        AddButton("Yenile", Icons.Refresh, LoadDataAsync, shortcut: Keys.F5);
        AddButton("Excel'e Aktar", Icons.Excel, () => { _grid!.ExportToExcel(FindForm()!, "Faturalar"); return Task.CompletedTask; });
        _onlyUnpaid.Properties.AutoWidth = true;
        _onlyUnpaid.CheckedChanged += async (_, _) => await RunAsync(LoadDataAsync);
        AddToolbarSeparator();
        AddToolbarControl(_onlyUnpaid);

        (_grid, _view) = GridSetup.CreateReadOnlyGrid(emptyText: "Gösterilecek fatura yok. Faturalar, Siparişler ekranında teslim alınan siparişlerden oluşturulur.");
        _view.Text(nameof(Invoice.DocumentNo), "Fatura No", 110);
        _view.Date(nameof(Invoice.DocumentDate), "Tarih");
        _view.Text("Supplier.CompanyName", "Tedarikçi", 240);
        _view.Text("PurchaseOrder.DocumentNo", "Sipariş No", 110);
        _view.Money(nameof(Invoice.GrandTotal), "Tutar (₺)", sum: true, width: 120);
        _view.Money(nameof(Invoice.PaidAmount), "Ödenen (₺)", sum: true, width: 120);
        _view.Money(nameof(Invoice.RemainingAmount), "Kalan (₺)", sum: true, width: 120);
        _view.Date(nameof(Invoice.DueDate), "Vade");
        _view.Text(nameof(Invoice.Status), "Durum", 120);
        _view.ColorizeStatusColumn(nameof(Invoice.Status));

        // Vadesi geçmiş faturalar kırmızı.
        _view.RowStyle += (_, e) =>
        {
            if (e.RowHandle >= 0 && _view.GetRow(e.RowHandle) is Invoice i && i.IsOverdue(DateTime.Today))
            {
                e.Appearance.BackColor = Color.FromArgb(StatusColors.IsDark ? 50 : 30, StatusColors.Red);
                e.Appearance.ForeColor = StatusColors.Red;
            }
        };
        _view.FocusedRowObjectChanged += (_, _) => ShowDetails();

        (_itemsGrid, _itemsView) = GridSetup.CreateReadOnlyGrid(showFindPanel: false, emptyText: "Kalemlerini görmek için bir fatura seçin.");
        _itemsView.Text("Product.Code", "Kod", 90);
        _itemsView.Text("Product.Name", "Ürün", 260);
        _itemsView.Number(nameof(InvoiceItem.Quantity), "Miktar");
        _itemsView.Money(nameof(InvoiceItem.UnitPrice), "Birim Fiyat");
        _itemsView.Money(nameof(InvoiceItem.NetAmount), "Net Tutar", sum: true);
        _itemsView.Number(nameof(InvoiceItem.VatRate), "KDV %", "n0", 60);
        _itemsView.Money(nameof(InvoiceItem.VatAmount), "KDV", sum: true);
        _itemsView.Money(nameof(InvoiceItem.LineTotal), "Toplam", sum: true);

        var split = new SplitContainerControl { Dock = DockStyle.Fill, Horizontal = false }.UseRatio(0.6);
        split.Panel1.Controls.Add(_grid);
        var detail = new GroupControl { Text = "Fatura Kalemleri", Dock = DockStyle.Fill };
        detail.Controls.Add(_itemsGrid);
        split.Panel2.Controls.Add(detail);
        Controls.Add(split);
        split.BringToFront();
    }

    public override string Caption => "Faturalar";
    public override string Description => "Tedarikçi faturaları, ödemeler ve vade takibi.";
    public override string IconKey => Icons.Invoice;

    private Invoice? Selected => _view.Focused<Invoice>();
    protected override bool FocusEntity(int id) => _view.FocusEntity<Invoice>(id);

    public override async Task LoadDataAsync()
    {
        var focusedId = Selected?.Id;
        _grid.DataSource = await Get<InvoiceService>().GetListAsync(_onlyUnpaid.Checked);
        if (focusedId is not null)
            for (var h = 0; h < _view.DataRowCount; h++)
                if (_view.GetRow(h) is Invoice i && i.Id == focusedId) { _view.FocusedRowHandle = h; break; }
        ShowDetails();
    }

    private Task PrintAsync()
    {
        if (Selected is { } invoice) Reports.ReportViewer.ShowPreview(new Reports.InvoiceReport(invoice));
        return Task.CompletedTask;
    }

    private void ShowDetails()
    {
        var invoice = Selected;
        _itemsGrid.DataSource = invoice?.Items.ToList();
        _pay.Enabled = invoice is { Status: InvoiceStatus.Odenmedi or InvoiceStatus.KismenOdendi };
        _print.Enabled = invoice is not null;
    }

    private async Task PayAsync()
    {
        if (Selected is not { } invoice) return;

        var amount = new SpinEdit();
        amount.Properties.MinValue = 0;
        amount.Properties.MaxValue = invoice.RemainingAmount;
        amount.Properties.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
        amount.Properties.DisplayFormat.FormatString = "n2";

        var result = XtraInputBox.Show(new XtraInputBoxArgs
        {
            Owner = FindForm(),
            Caption = $"Ödeme Gir - {invoice.DocumentNo}",
            Prompt = $"{invoice.Supplier.CompanyName}\nKalan borç: {invoice.RemainingAmount:N2} ₺\n\nÖdeme tutarı:",
            DefaultResponse = invoice.RemainingAmount,
            Editor = amount
        });
        if (result is null) return;

        await Get<InvoiceService>().RegisterPaymentAsync(invoice.Id, Convert.ToDecimal(result));
        await LoadDataAsync();
    }
}
