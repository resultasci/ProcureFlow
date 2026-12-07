using System.ComponentModel;
using DevExpress.Data;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraEditors.Repository;
using DevExpress.XtraGrid.Views.Grid;
using DevExpress.XtraLayout;
using ProcureFlow.Business.Ai;
using ProcureFlow.Business.Services;
using ProcureFlow.Entities.Catalog;
using ProcureFlow.Entities.Requests;
using ProcureFlow.WinUI.Infrastructure;

namespace ProcureFlow.WinUI.Forms;

/// <summary>Satın alma talebi ve kalemlerinin girildiği pencere.</summary>
public class PurchaseRequestEditForm : XtraForm
{
    /// <summary>Izgarada düzenlenen kalem satırı.</summary>
    public sealed class ItemRow
    {
        public int Id { get; set; }
        public int ProductId { get; set; }
        public decimal Quantity { get; set; } = 1;
        public string? Note { get; set; }
    }

    private readonly PurchaseRequestService _service;
    private readonly PurchaseRequest? _existing;
    private readonly Dictionary<int, Product> _products;
    private readonly BudgetStatus _budget;
    private readonly Func<string, Task<AiRequestDraft>>? _aiDrafter;

    private readonly TextEdit _title = new();
    private readonly DateEdit _neededBy = new();
    private readonly MemoEdit _description = new();
    private readonly BindingList<ItemRow> _items = new();
    private readonly LabelControl _totalLabel = new();
    private readonly LabelControl _budgetLabel = new();

    public PurchaseRequest? SavedRequest { get; private set; }

    public PurchaseRequestEditForm(
        PurchaseRequestService service,
        IReadOnlyList<Product> products,
        BudgetStatus budget,
        PurchaseRequest? existing = null,
        IEnumerable<PurchaseRequestItem>? suggestedItems = null,
        Func<string, Task<AiRequestDraft>>? aiDrafter = null)
    {
        _service = service;
        _existing = existing;
        _products = products.ToDictionary(p => p.Id);
        _budget = budget;
        _aiDrafter = aiDrafter;

        BuildUi(products);

        if (existing is not null)
        {
            _title.Text = existing.Title;
            _neededBy.EditValue = existing.NeededByDate;
            _description.Text = existing.Description;
            foreach (var item in existing.Items)
                _items.Add(new ItemRow { Id = item.Id, ProductId = item.ProductId, Quantity = item.Quantity, Note = item.Note });
        }
        else
        {
            _neededBy.EditValue = DateTime.Today.AddDays(14);
            foreach (var item in suggestedItems ?? Enumerable.Empty<PurchaseRequestItem>())
                _items.Add(new ItemRow { ProductId = item.ProductId, Quantity = item.Quantity, Note = item.Note });
            if (suggestedItems is not null)
                _title.Text = "Kritik stok yenileme";
        }

        UpdateTotals();
    }

    private void BuildUi(IReadOnlyList<Product> products)
    {
        Text = _existing is null ? "Yeni Satın Alma Talebi" : $"Talep Düzenle - {_existing.RequestNo}";
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        ClientSize = new Size(900, 620);
        IconOptions.SvgImage = Icons.Get(Icons.Request);

        var layout = new LayoutControl { Dock = DockStyle.Fill };
        Controls.Add(layout);

        _title.Properties.MaxLength = 200;
        _title.Properties.NullValuePrompt = "Örn. Yeni personel için bilgisayar";
        _description.Properties.MaxLength = 1000;

        var (grid, view) = EditableGrid.Create(allowNewRows: true);
        grid.DataSource = _items;
        ConfigureItemsGrid(view, products);

        var removeButton = new SimpleButton { Text = "Seçili Kalemi Sil" };
        removeButton.ImageOptions.SvgImage = Icons.Get(Icons.Delete);
        removeButton.ImageOptions.SvgImageSize = new Size(16, 16);
        removeButton.Click += (_, _) => { if (view.Focused<ItemRow>() is { } row) _items.Remove(row); };

        _totalLabel.Appearance.Font = new Font("Segoe UI Semibold", 11f);
        _budgetLabel.AutoSizeMode = LabelAutoSizeMode.Vertical;

        layout.BeginUpdate();
        layout.Root.AddItem("Talep başlığı", _title);
        var neededItem = layout.Root.AddItem("İhtiyaç tarihi", _neededBy);
        var descItem = layout.Root.AddItem("Açıklama", _description);
        descItem.SizeConstraintsType = SizeConstraintsType.Custom;
        descItem.MinSize = new Size(100, 60);
        descItem.MaxSize = new Size(0, 60);
        var gridItem = layout.Root.AddItem("Kalemler", grid);
        gridItem.TextLocation = DevExpress.Utils.Locations.Top;
        layout.Root.AddItem(string.Empty, removeButton).TextVisible = false;
        layout.Root.AddItem(string.Empty, _totalLabel).TextVisible = false;
        layout.Root.AddItem(string.Empty, _budgetLabel).TextVisible = false;
        layout.EndUpdate();
        _ = neededItem;

        // Genişlik baştan verilir; aksi halde sağa sabitlenen butonlar panel genişleyince pencere dışına kayar.
        var buttons = new PanelControl { Dock = DockStyle.Bottom, Width = ClientSize.Width, Height = 54, BorderStyle = BorderStyles.NoBorder };
        var save = Button("Taslak Olarak Kaydet", Icons.Approve, 180);
        var saveAndSubmit = Button("Kaydet ve Onaya Gönder", Icons.Send, 200);
        var cancel = Button("Vazgeç", Icons.Cancel, 100);
        cancel.DialogResult = DialogResult.Cancel;
        cancel.Location = new Point(ClientSize.Width - 112, 10);
        saveAndSubmit.Location = new Point(ClientSize.Width - 324, 10);
        save.Location = new Point(ClientSize.Width - 516, 10);
        foreach (var b in new[] { save, saveAndSubmit, cancel })
        {
            b.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            buttons.Controls.Add(b);
        }
        if (_aiDrafter is not null)
        {
            var ai = Button("Yapay Zeka ile Doldur", Icons.Ai, 190);
            ai.Location = new Point(12, 10);
            ai.ToolTip = "İhtiyacınızı serbest metinle yazın; yapay zeka katalogdan uygun ürün ve miktarları önersin.";
            ai.Click += async (_, _) => await FillWithAiAsync();
            buttons.Controls.Add(ai);
        }
        Controls.Add(buttons);
        layout.BringToFront();
        CancelButton = cancel;

        save.Click += async (_, _) => await SaveAsync(submit: false);
        saveAndSubmit.Click += async (_, _) => await SaveAsync(submit: true);
    }

    /// <summary>Serbest metinle anlatılan ihtiyaçtan yapay zeka ile kalem önerisi alır ve ızgaraya ekler.</summary>
    private async Task FillWithAiAsync()
    {
        var editor = new MemoEdit { Height = 110 };
        editor.Properties.MaxLength = 1000;
        editor.Properties.NullValuePrompt = "Örn. Ocak ayında 4 yeni yazılımcı başlıyor; her birine dizüstü, ikinci monitör, klavye-fare seti gerekiyor.";
        editor.Properties.ShowNullValuePromptWhenFocused = true;

        var need = XtraInputBox.Show(new XtraInputBoxArgs
        {
            Owner = this,
            Caption = "Yapay Zeka ile Talep Oluştur",
            Prompt = "İhtiyacınızı kendi cümlelerinizle anlatın:",
            DefaultResponse = string.Empty,
            Editor = editor
        }) as string;
        if (string.IsNullOrWhiteSpace(need)) return;

        var overlay = DevExpress.XtraSplashScreen.SplashScreenManager.ShowOverlayForm(this);
        AiRequestDraft draft;
        try
        {
            draft = await _aiDrafter!(need);
        }
        catch (Exception ex)
        {
            DevExpress.XtraSplashScreen.SplashScreenManager.CloseOverlayForm(overlay);
            Messages.ShowError(this, ex);
            return;
        }
        DevExpress.XtraSplashScreen.SplashScreenManager.CloseOverlayForm(overlay);

        if (string.IsNullOrWhiteSpace(_title.Text))
            _title.Text = draft.Title;
        if (string.IsNullOrWhiteSpace(_description.Text))
            _description.Text = need.Trim();

        // Boş satırları temizle, aynı ürün varsa miktarı artır.
        foreach (var empty in _items.Where(i => i.ProductId == 0).ToList())
            _items.Remove(empty);
        foreach (var item in draft.Items.Where(i => _products.ContainsKey(i.Product.Id)))
        {
            var existing = _items.FirstOrDefault(r => r.ProductId == item.Product.Id);
            if (existing is not null)
                existing.Quantity += item.Quantity;
            else
                _items.Add(new ItemRow { ProductId = item.Product.Id, Quantity = item.Quantity, Note = item.Reason });
        }
        _items.ResetBindings();

        var message = draft.Items.Count == 0
            ? "Yapay zeka katalogda bu ihtiyaca uygun ürün bulamadı."
            : $"Yapay zeka {draft.Items.Count} kalem önerdi ve tabloya eklendi. Miktarları kontrol edip gerekirse düzeltin.";
        if (draft.Note is not null)
            message += "\n\nNot: " + draft.Note;
        if (draft.UnknownCodes.Count > 0)
            message += $"\n\nKatalogda bulunmayan {draft.UnknownCodes.Count} öneri güvenlik için atlandı.";
        Messages.Info(this, message);
    }

    private static SimpleButton Button(string text, string icon, int width)
    {
        var b = new SimpleButton { Text = text, Size = new Size(width, 32) };
        b.ImageOptions.SvgImage = Icons.Get(icon);
        b.ImageOptions.SvgImageSize = new Size(16, 16);
        return b;
    }

    private void ConfigureItemsGrid(GridView view, IReadOnlyList<Product> products)
    {
        var productLookup = new RepositoryItemSearchLookUpEdit
        {
            DataSource = products,
            ValueMember = nameof(Product.Id),
            DisplayMember = nameof(Product.Name),
            NullText = "Ürün seçin..."
        };
        productLookup.PopupView.Columns.AddVisible(nameof(Product.Code), "Kod").Width = 80;
        productLookup.PopupView.Columns.AddVisible(nameof(Product.Name), "Ürün").Width = 260;
        productLookup.PopupView.Columns.AddVisible("Category.Name", "Kategori").Width = 140;
        var price = productLookup.PopupView.Columns.AddVisible(nameof(Product.EstimatedUnitPrice), "Tahmini Fiyat");
        price.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
        price.DisplayFormat.FormatString = "n2";

        var productCol = view.Columns.AddVisible(nameof(ItemRow.ProductId), "Ürün");
        productCol.ColumnEdit = productLookup;
        productCol.Width = 320;

        view.Columns.AddVisible(nameof(ItemRow.Quantity), "Miktar").WithSpin(0, 1_000_000, 2).Width = 90;

        var unit = view.Columns.AddVisible("Unit", "Birim");
        unit.UnboundDataType = typeof(string);
        unit.ReadOnly().Width = 70;

        var unitPrice = view.Columns.AddVisible("UnitPrice", "Tahmini Birim Fiyat");
        unitPrice.UnboundDataType = typeof(decimal);
        unitPrice.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
        unitPrice.DisplayFormat.FormatString = "n2";
        unitPrice.ReadOnly().Width = 120;

        var total = view.Columns.AddVisible("LineTotal", "Tahmini Tutar");
        total.UnboundDataType = typeof(decimal);
        total.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
        total.DisplayFormat.FormatString = "n2";
        total.Summary.Add(SummaryItemType.Sum, "LineTotal", "{0:n2} ₺");
        total.ReadOnly().Width = 120;

        view.Columns.AddVisible(nameof(ItemRow.Note), "Not").Width = 180;

        view.CustomUnboundColumnData += (_, e) =>
        {
            if (!e.IsGetData || e.Row is not ItemRow row || !_products.TryGetValue(row.ProductId, out var product)) return;
            e.Value = e.Column.FieldName switch
            {
                "Unit" => EnumTexts.Get(product.Unit),
                "UnitPrice" => product.EstimatedUnitPrice,
                "LineTotal" => product.EstimatedUnitPrice * row.Quantity,
                _ => e.Value
            };
        };
        view.CellValueChanged += (_, _) => UpdateTotals();
        _items.ListChanged += (_, _) => UpdateTotals();
    }

    private decimal EstimatedTotal =>
        _items.Sum(i => _products.TryGetValue(i.ProductId, out var p) ? p.EstimatedUnitPrice * i.Quantity : 0);

    private void UpdateTotals()
    {
        var total = EstimatedTotal;
        _totalLabel.Text = $"Tahmini talep tutarı: {total:N2} ₺";

        var remainingAfter = _budget.Remaining - total;
        _budgetLabel.Text =
            $"Departman yıllık bütçesi: {_budget.AnnualBudget:N2} ₺  •  Onaylı taleplere ayrılan: {_budget.Committed:N2} ₺  •  " +
            $"Kalan: {_budget.Remaining:N2} ₺" + (remainingAfter < 0 ? "   ⚠ Bu talep kalan bütçeyi aşıyor!" : string.Empty);
        _budgetLabel.Appearance.ForeColor = remainingAfter < 0 ? StatusColors.Red : StatusColors.Muted; // her hesaplamada yenilenir
    }

    private async Task SaveAsync(bool submit)
    {
        Validate();
        UseWaitCursor = true;
        try
        {
            var request = new PurchaseRequest
            {
                Id = _existing?.Id ?? 0,
                Title = _title.Text.Trim(),
                Description = string.IsNullOrWhiteSpace(_description.Text) ? null : _description.Text.Trim(),
                NeededByDate = _neededBy.EditValue as DateTime?,
                RequestDate = _existing?.RequestDate ?? DateTime.Today,
                RowVersion = _existing?.RowVersion
            };
            foreach (var row in _items.Where(r => r.ProductId > 0))
                request.Items.Add(new PurchaseRequestItem { Id = row.Id, ProductId = row.ProductId, Quantity = row.Quantity, Note = row.Note });

            if (_existing is null)
            {
                SavedRequest = await _service.CreateAsync(request);
            }
            else
            {
                await _service.UpdateAsync(request);
                SavedRequest = _existing;
            }

            if (submit)
                await _service.SubmitForApprovalAsync(SavedRequest.Id);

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
