using System.ComponentModel;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using ProcureFlow.Business.Services;
using ProcureFlow.Entities.Documents;
using ProcureFlow.WinUI.Infrastructure;

namespace ProcureFlow.WinUI.Forms;

/// <summary>Mal kabul: tedarikçiden gelen miktarların sipariş kalemlerine işlendiği pencere.</summary>
public class ReceiveGoodsForm : XtraForm
{
    public sealed class Row
    {
        public int ItemId { get; init; }
        public string Product { get; init; } = string.Empty;
        public decimal Ordered { get; init; }
        public decimal AlreadyReceived { get; init; }
        public decimal Remaining { get; init; }
        public decimal Incoming { get; set; }
    }

    private readonly PurchaseOrderService _service;
    private readonly PurchaseOrder _order;
    private readonly BindingList<Row> _rows = new();

    public ReceiveGoodsForm(PurchaseOrderService service, PurchaseOrder order)
    {
        _service = service;
        _order = order;
        foreach (var item in order.Items.Where(i => i.RemainingQuantity > 0))
            _rows.Add(new Row
            {
                ItemId = item.Id,
                Product = $"{item.Product.Code} - {item.Product.Name}",
                Ordered = item.Quantity,
                AlreadyReceived = item.ReceivedQuantity,
                Remaining = item.RemainingQuantity
            });
        BuildUi();
    }

    private void BuildUi()
    {
        Text = $"Mal Kabul - {_order.DocumentNo} ({_order.Supplier.CompanyName})";
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        ClientSize = new Size(780, 420);
        IconOptions.SvgImage = Icons.Get(Icons.Receive);

        var info = new LabelControl
        {
            Dock = DockStyle.Top,
            AutoSizeMode = LabelAutoSizeMode.Vertical,
            Padding = new Padding(10),
            Text = "Tedarikçiden gelen miktarları \"Gelen\" sütununa girin. Kısmi teslimat yapılabilir; " +
                   "girilen miktarlar ürün stoğuna eklenir."
        };

        var (grid, view) = EditableGrid.Create(allowNewRows: false);
        grid.DataSource = _rows;
        view.Columns.AddVisible(nameof(Row.Product), "Ürün").ReadOnly().Width = 300;
        view.Columns.AddVisible(nameof(Row.Ordered), "Sipariş").ReadOnly().Width = 80;
        view.Columns.AddVisible(nameof(Row.AlreadyReceived), "Daha Önce Gelen").ReadOnly().Width = 110;
        view.Columns.AddVisible(nameof(Row.Remaining), "Kalan").ReadOnly().Width = 80;
        var incoming = view.Columns.AddVisible(nameof(Row.Incoming), "Gelen").WithSpin(0, 1_000_000);
        incoming.Width = 100;
        incoming.AppearanceCell.FontStyleDelta = FontStyle.Bold;
        view.ValidatingEditor += (_, e) =>
        {
            if (view.FocusedColumn == incoming && view.Focused<Row>() is { } row && Convert.ToDecimal(e.Value) > row.Remaining)
            {
                e.Valid = false;
                e.ErrorText = $"En fazla {row.Remaining:N2} girilebilir.";
            }
        };

        // Genişlik baştan verilir; aksi halde sağa sabitlenen butonlar panel genişleyince pencere dışına kayar.
        var buttons = new PanelControl { Dock = DockStyle.Bottom, Width = ClientSize.Width, Height = 54, BorderStyle = BorderStyles.NoBorder };
        var fill = new SimpleButton { Text = "Tümü Eksiksiz Geldi", Size = new Size(170, 32), Location = new Point(10, 10) };
        fill.Click += (_, _) => { foreach (var r in _rows) r.Incoming = r.Remaining; view.RefreshData(); };
        var save = new SimpleButton { Text = "Mal Kabulü Kaydet", Size = new Size(160, 32), Location = new Point(ClientSize.Width - 284, 10) };
        save.ImageOptions.SvgImage = Icons.Get(Icons.Receive);
        save.ImageOptions.SvgImageSize = new Size(16, 16);
        var cancel = new SimpleButton { Text = "Vazgeç", Size = new Size(100, 32), Location = new Point(ClientSize.Width - 112, 10), DialogResult = DialogResult.Cancel };
        save.Anchor = cancel.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        buttons.Controls.AddRange(new Control[] { fill, save, cancel });

        Controls.Add(grid);
        Controls.Add(info);
        Controls.Add(buttons);
        grid.BringToFront();
        CancelButton = cancel;

        save.Click += async (_, _) =>
        {
            Validate();
            try
            {
                await _service.ReceiveGoodsAsync(_order.Id, _rows.ToDictionary(r => r.ItemId, r => r.Incoming));
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                Messages.ShowError(this, ex);
            }
        };
    }
}
