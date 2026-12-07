using System.ComponentModel;
using DevExpress.Data;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraGrid.Views.Grid;
using DevExpress.XtraLayout;
using ProcureFlow.Business.Services;
using ProcureFlow.Entities.Documents;
using ProcureFlow.Entities.Requests;
using ProcureFlow.Entities.Suppliers;
using ProcureFlow.WinUI.Infrastructure;

namespace ProcureFlow.WinUI.Forms;

/// <summary>Bir talep için tedarikçi teklifinin girildiği pencere. Kalemler talepten hazır gelir.</summary>
public class QuotationEditForm : XtraForm
{
    public sealed class ItemRow
    {
        public int ProductId { get; init; }
        public string ProductName { get; init; } = string.Empty;
        public decimal Quantity { get; set; }
        public decimal UnitPrice { get; set; }
        public decimal VatRate { get; set; } = 20;
        public decimal DiscountRate { get; set; }

        public decimal LineTotal
        {
            get
            {
                var net = Quantity * UnitPrice * (1 - DiscountRate / 100m);
                return Math.Round(net * (1 + VatRate / 100m), 2);
            }
        }
    }

    private readonly QuotationService _service;
    private readonly PurchaseRequest _request;
    private readonly BindingList<ItemRow> _items = new();

    private readonly LookUpEdit _supplier = new();
    private readonly DateEdit _date = new();
    private readonly DateEdit _validUntil = new();
    private readonly SpinEdit _deliveryDays = new();
    private readonly MemoEdit _notes = new();
    private readonly LabelControl _total = new();

    public QuotationEditForm(QuotationService service, PurchaseRequest request, IReadOnlyList<Supplier> suppliers)
    {
        _service = service;
        _request = request;

        foreach (var item in request.Items)
            _items.Add(new ItemRow
            {
                ProductId = item.ProductId,
                ProductName = $"{item.Product.Code} - {item.Product.Name}",
                Quantity = item.Quantity,
                UnitPrice = item.Product.EstimatedUnitPrice
            });

        BuildUi(suppliers);
    }

    private void BuildUi(IReadOnlyList<Supplier> suppliers)
    {
        Text = $"Yeni Teklif - {_request.RequestNo} {_request.Title}";
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        ClientSize = new Size(900, 600);
        IconOptions.SvgImage = Icons.Get(Icons.Quotation);

        _supplier.Properties.DataSource = suppliers;
        _supplier.Properties.ValueMember = nameof(Supplier.Id);
        _supplier.Properties.DisplayMember = nameof(Supplier.CompanyName);
        _supplier.Properties.Columns.Add(new LookUpColumnInfo(nameof(Supplier.CompanyName), "Firma"));
        _supplier.Properties.Columns.Add(new LookUpColumnInfo(nameof(Supplier.City), "Şehir"));
        _supplier.Properties.Columns.Add(new LookUpColumnInfo(nameof(Supplier.Rating), "Puan"));
        _supplier.Properties.NullText = "Tedarikçi seçin...";

        _date.EditValue = DateTime.Today;
        _validUntil.EditValue = DateTime.Today.AddDays(15);
        _deliveryDays.Properties.MinValue = 0;
        _deliveryDays.Properties.MaxValue = 365;
        _deliveryDays.Properties.IsFloatValue = false;
        _deliveryDays.EditValue = 7;
        _notes.Properties.MaxLength = 1000;

        var (grid, view) = EditableGrid.Create(allowNewRows: false);
        grid.DataSource = _items;
        view.Columns.AddVisible(nameof(ItemRow.ProductName), "Ürün").ReadOnly().Width = 300;
        view.Columns.AddVisible(nameof(ItemRow.Quantity), "Miktar").WithSpin(0.001m, 1_000_000).Width = 80;
        view.Columns.AddVisible(nameof(ItemRow.UnitPrice), "Birim Fiyat (₺)").WithSpin().Width = 110;
        view.Columns.AddVisible(nameof(ItemRow.DiscountRate), "İskonto %").WithSpin(0, 100).Width = 80;
        view.Columns.AddVisible(nameof(ItemRow.VatRate), "KDV %").WithSpin(0, 100).Width = 70;
        var total = view.Columns.AddVisible(nameof(ItemRow.LineTotal), "Tutar (KDV dahil)");
        total.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
        total.DisplayFormat.FormatString = "n2";
        total.Summary.Add(SummaryItemType.Sum, nameof(ItemRow.LineTotal), "{0:n2} ₺");
        total.ReadOnly().Width = 130;
        view.CellValueChanged += (_, _) => { view.RefreshData(); UpdateTotal(); };

        _total.Appearance.Font = new Font("Segoe UI Semibold", 11f);

        var layout = new LayoutControl { Dock = DockStyle.Fill };
        layout.BeginUpdate();
        layout.Root.AddItem("Tedarikçi", _supplier);
        layout.Root.AddItem("Teklif tarihi", _date);
        layout.Root.AddItem("Geçerlilik tarihi", _validUntil);
        layout.Root.AddItem("Teslim süresi (gün)", _deliveryDays);
        var gridItem = layout.Root.AddItem("Teklif kalemleri (fiyatları tedarikçinin teklifine göre girin)", grid);
        gridItem.TextLocation = DevExpress.Utils.Locations.Top;
        var notes = layout.Root.AddItem("Notlar", _notes);
        notes.SizeConstraintsType = SizeConstraintsType.Custom;
        notes.MinSize = new Size(100, 50);
        notes.MaxSize = new Size(0, 50);
        layout.Root.AddItem(string.Empty, _total).TextVisible = false;
        layout.EndUpdate();
        Controls.Add(layout);

        // Genişlik baştan verilir; aksi halde sağa sabitlenen butonlar panel genişleyince pencere dışına kayar.
        var buttons = new PanelControl { Dock = DockStyle.Bottom, Width = ClientSize.Width, Height = 54, BorderStyle = BorderStyles.NoBorder };
        var save = new SimpleButton { Text = "Teklifi Kaydet", Size = new Size(140, 32), Location = new Point(ClientSize.Width - 264, 10) };
        save.ImageOptions.SvgImage = Icons.Get(Icons.Approve);
        save.ImageOptions.SvgImageSize = new Size(16, 16);
        var cancel = new SimpleButton { Text = "Vazgeç", Size = new Size(100, 32), Location = new Point(ClientSize.Width - 112, 10), DialogResult = DialogResult.Cancel };
        save.Anchor = cancel.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        buttons.Controls.AddRange(new Control[] { save, cancel });
        Controls.Add(buttons);
        layout.BringToFront();
        CancelButton = cancel;
        save.Click += async (_, _) => await SaveAsync();

        UpdateTotal();
    }

    private void UpdateTotal() => _total.Text = $"Teklif toplamı (KDV dahil): {_items.Sum(i => i.LineTotal):N2} ₺";

    private async Task SaveAsync()
    {
        Validate();
        UseWaitCursor = true;
        try
        {
            var quotation = new Quotation
            {
                PurchaseRequestId = _request.Id,
                SupplierId = _supplier.EditValue is int id ? id : 0,
                DocumentDate = (DateTime)_date.EditValue,
                ValidUntil = (DateTime)_validUntil.EditValue,
                DeliveryDays = Convert.ToInt32(_deliveryDays.Value),
                Notes = string.IsNullOrWhiteSpace(_notes.Text) ? null : _notes.Text.Trim()
            };
            foreach (var row in _items)
                quotation.Items.Add(new QuotationItem
                {
                    ProductId = row.ProductId,
                    Quantity = row.Quantity,
                    UnitPrice = row.UnitPrice,
                    VatRate = row.VatRate,
                    SupplierDiscountRate = row.DiscountRate
                });

            await _service.CreateAsync(quotation);
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            Messages.ShowError(this, ex);
        }
        finally
        {
            UseWaitCursor = false;
        }
    }
}
