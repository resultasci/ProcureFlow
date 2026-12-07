using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using ProcureFlow.Business.Services;
using ProcureFlow.Entities.Documents;
using ProcureFlow.Entities.Enums;
using ProcureFlow.WinUI.Forms;
using ProcureFlow.WinUI.Infrastructure;

namespace ProcureFlow.WinUI.Modules;

public class PurchaseOrdersModule : ModuleBase
{
    private readonly GridControl _grid;
    private readonly GridView _view;
    private readonly GridControl _itemsGrid;
    private readonly GridView _itemsView;
    private readonly SimpleButton _send;
    private readonly SimpleButton _receive;
    private readonly SimpleButton _invoice;
    private readonly SimpleButton _cancel;
    private readonly SimpleButton _print;

    public PurchaseOrdersModule(IServiceProvider services) : base(services)
    {
        _send = AddButton("Tedarikçiye Gönder", Icons.Send, SendAsync);
        _receive = AddButton("Mal Kabul", Icons.Receive, ReceiveAsync);
        _invoice = AddButton("Fatura Oluştur", Icons.Invoice, CreateInvoiceAsync);
        _cancel = AddButton("İptal Et", Icons.Cancel, CancelAsync);
        AddButton("Ekler", Icons.Attach, () => Selected is { } r ? ShowAttachmentsAsync("PurchaseOrder", r.Id, r.DocumentNo) : Task.CompletedTask,
            "Seçili belgeye teklif, fatura, irsaliye gibi dosyalar ekler ya da eklenmiş dosyaları açar.", showOverlay: false);
        AddButton("Geçmiş", Icons.History, () => Selected is { } r ? ShowHistoryAsync("PurchaseOrder", r.Id, r.DocumentNo) : Task.CompletedTask,
            "Seçili siparişte kimin ne zaman neyi değiştirdiğini gösterir.", showOverlay: false);
        _print = AddButton("Sipariş Formu", Icons.Print, PrintAsync, "Siparişi imza alanlı form olarak açar; yazdırılabilir veya PDF olarak kaydedilebilir.", showOverlay: false, shortcut: Keys.Control | Keys.P);
        AddToolbarSeparator();
        AddButton("Yenile", Icons.Refresh, LoadDataAsync, shortcut: Keys.F5);
        AddButton("Excel'e Aktar", Icons.Excel, () => { _grid!.ExportToExcel(FindForm()!, "Siparisler"); return Task.CompletedTask; });

        (_grid, _view) = GridSetup.CreateReadOnlyGrid(emptyText: "Henüz sipariş yok. Siparişler, Teklif Karşılaştırma ekranında kabul edilen tekliflerden oluşur.");
        _view.Text(nameof(PurchaseOrder.DocumentNo), "Sipariş No", 110);
        _view.Date(nameof(PurchaseOrder.DocumentDate), "Tarih");
        _view.Text("Supplier.CompanyName", "Tedarikçi", 240);
        _view.Date(nameof(PurchaseOrder.ExpectedDeliveryDate), "Beklenen Teslim", 110);
        _view.Money(nameof(PurchaseOrder.SubTotal), "Ara Toplam (₺)");
        _view.Money(nameof(PurchaseOrder.VatTotal), "KDV (₺)");
        _view.Money(nameof(PurchaseOrder.GrandTotal), "Genel Toplam (₺)", sum: true, width: 130);
        _view.Text(nameof(PurchaseOrder.Status), "Durum", 150);
        _view.Text(nameof(PurchaseOrder.Notes), "Not", 200);
        _view.ColorizeStatusColumn(nameof(PurchaseOrder.Status));

        // Teslim tarihi geçmiş ve hâlâ beklenen siparişleri vurgula.
        _view.RowCellStyle += (_, e) =>
        {
            if (e.Column.FieldName != nameof(PurchaseOrder.ExpectedDeliveryDate) || _view.GetRow(e.RowHandle) is not PurchaseOrder o) return;
            if (o.Status is OrderStatus.TedarikciyeGonderildi or OrderStatus.KismenTeslimAlindi && o.ExpectedDeliveryDate < DateTime.Today)
                e.Appearance.ForeColor = StatusColors.Red;
        };
        _view.FocusedRowObjectChanged += (_, _) => ShowDetails();

        (_itemsGrid, _itemsView) = GridSetup.CreateReadOnlyGrid(showFindPanel: false, emptyText: "Kalemlerini görmek için bir sipariş seçin.");
        _itemsView.Text("Product.Code", "Kod", 90);
        _itemsView.Text("Product.Name", "Ürün", 260);
        _itemsView.Number(nameof(PurchaseOrderItem.Quantity), "Sipariş");
        _itemsView.Number(nameof(PurchaseOrderItem.ReceivedQuantity), "Teslim Alınan");
        _itemsView.Number(nameof(PurchaseOrderItem.RemainingQuantity), "Kalan");
        _itemsView.Money(nameof(PurchaseOrderItem.UnitPrice), "Birim Fiyat");
        _itemsView.Number(nameof(PurchaseOrderItem.VatRate), "KDV %", "n0", 60);
        _itemsView.Money(nameof(PurchaseOrderItem.LineTotal), "Tutar", sum: true);

        var split = new SplitContainerControl { Dock = DockStyle.Fill, Horizontal = false }.UseRatio(0.6);
        split.Panel1.Controls.Add(_grid);
        var detail = new GroupControl { Text = "Sipariş Kalemleri", Dock = DockStyle.Fill };
        detail.Controls.Add(_itemsGrid);
        split.Panel2.Controls.Add(detail);
        Controls.Add(split);
        split.BringToFront();
    }

    public override string Caption => "Siparişler";
    public override string Description => "Tedarikçiye gönderilen siparişler, mal kabulü ve faturalama.";
    public override string IconKey => Icons.Order;

    private PurchaseOrderService Service => Get<PurchaseOrderService>();
    private PurchaseOrder? Selected => _view.Focused<PurchaseOrder>();
    protected override bool FocusEntity(int id) => _view.FocusEntity<PurchaseOrder>(id);

    public override async Task LoadDataAsync()
    {
        var focusedId = Selected?.Id;
        _grid.DataSource = await Service.GetListAsync();
        if (focusedId is not null)
            for (var h = 0; h < _view.DataRowCount; h++)
                if (_view.GetRow(h) is PurchaseOrder o && o.Id == focusedId) { _view.FocusedRowHandle = h; break; }
        ShowDetails();
    }

    private async Task PrintAsync()
    {
        if (Selected is not { } order) return;
        var detail = await Get<PurchaseOrderService>().GetDetailAsync(order.Id);
        Reports.ReportViewer.ShowPreview(new Reports.PurchaseOrderReport(detail));
    }

    private void ShowDetails()
    {
        var order = Selected;
        _itemsGrid.DataSource = order?.Items.ToList();
        _send.Enabled = order is { Status: OrderStatus.Olusturuldu };
        _receive.Enabled = order is { Status: OrderStatus.TedarikciyeGonderildi or OrderStatus.KismenTeslimAlindi };
        _invoice.Enabled = order is { Status: OrderStatus.KismenTeslimAlindi or OrderStatus.TeslimAlindi };
        _cancel.Enabled = order is { Status: OrderStatus.Olusturuldu or OrderStatus.TedarikciyeGonderildi } && order.Items.All(i => i.ReceivedQuantity == 0);
        _print.Enabled = order is not null;
    }

    private async Task SendAsync()
    {
        if (Selected is not { } o) return;
        if (!Messages.Confirm(FindForm(), $"{o.DocumentNo} numaralı sipariş {o.Supplier.CompanyName} firmasına gönderildi olarak işaretlensin mi?")) return;
        await Service.MarkAsSentAsync(o.Id);
        await LoadDataAsync();
    }

    private async Task ReceiveAsync()
    {
        if (Selected is not { } o) return;
        var order = await Service.GetDetailAsync(o.Id);
        using var form = new ReceiveGoodsForm(Service, order);
        if (form.ShowDialog(FindForm()) == DialogResult.OK)
        {
            await LoadDataAsync();
            Messages.Toast(FindForm(), "Mal kabulü kaydedildi, ürün stokları güncellendi.");
        }
    }

    private async Task CreateInvoiceAsync()
    {
        if (Selected is not { } o) return;

        var term = new SpinEdit();
        term.Properties.MinValue = 0;
        term.Properties.MaxValue = 365;
        term.Properties.IsFloatValue = false;
        var result = XtraInputBox.Show(new XtraInputBoxArgs
        {
            Owner = FindForm(),
            Caption = $"Fatura Oluştur - {o.DocumentNo}",
            Prompt = "Ödeme vadesi (gün):",
            DefaultResponse = 30,
            Editor = term
        });
        if (result is null) return;

        var invoice = await Get<InvoiceService>().CreateFromOrderAsync(o.Id, Convert.ToInt32(result));
        await LoadDataAsync();
        if (Messages.Confirm(FindForm(),
                $"{invoice.DocumentNo} numaralı fatura oluşturuldu ({invoice.GrandTotal:N2} ₺, vade {invoice.DueDate:dd.MM.yyyy}).\n\nFaturalar ekranına gitmek ister misiniz?"))
            RequestOpen<InvoicesModule>();
    }

    private async Task CancelAsync()
    {
        if (Selected is not { } o) return;
        if (!Messages.Confirm(FindForm(), $"{o.DocumentNo} numaralı sipariş iptal edilsin mi? Bu işlem geri alınamaz.")) return;
        await Service.CancelAsync(o.Id);
        await LoadDataAsync();
    }
}
