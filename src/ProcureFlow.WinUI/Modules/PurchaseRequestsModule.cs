using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using ProcureFlow.Business.Services;
using ProcureFlow.Entities.Enums;
using ProcureFlow.Entities.Requests;
using ProcureFlow.WinUI.Forms;
using ProcureFlow.WinUI.Infrastructure;

namespace ProcureFlow.WinUI.Modules;

public class PurchaseRequestsModule : ModuleBase
{
    private readonly GridControl _grid;
    private readonly GridView _view;
    private readonly GridControl _itemsGrid;
    private readonly GridView _itemsView;
    private readonly LabelControl _detailInfo = new();
    private readonly LookUpEdit _statusFilter = new();
    private readonly StepProgressBar _progress = new();

    private readonly SimpleButton _edit;
    private readonly SimpleButton _submit;
    private readonly SimpleButton _approve;
    private readonly SimpleButton _reject;
    private readonly SimpleButton _cancel;

    public PurchaseRequestsModule(IServiceProvider services) : base(services)
    {
        AddButton("Yeni Talep", Icons.Add, () => NewRequestAsync(), shortcut: Keys.Control | Keys.N, primary: true);
        _edit = AddButton("Düzenle", Icons.Edit, EditAsync, shortcut: Keys.F2);
        _submit = AddButton("Onaya Gönder", Icons.Send, SubmitAsync);
        AddToolbarSeparator();
        _approve = AddButton("Onayla", Icons.Approve, ApproveAsync);
        _reject = AddButton("Reddet", Icons.Reject, RejectAsync);
        _cancel = AddButton("İptal Et", Icons.Cancel, CancelAsync);
        AddButton("Ekler", Icons.Attach, () => Selected is { } r ? ShowAttachmentsAsync("PurchaseRequest", r.Id, r.RequestNo) : Task.CompletedTask,
            "Seçili belgeye teklif, fatura, irsaliye gibi dosyalar ekler ya da eklenmiş dosyaları açar.", showOverlay: false);
        AddButton("Geçmiş", Icons.History, () => Selected is { } r ? ShowHistoryAsync("PurchaseRequest", r.Id, r.RequestNo) : Task.CompletedTask,
            "Seçili talepte kimin ne zaman neyi değiştirdiğini gösterir.", showOverlay: false);
        AddToolbarSeparator();
        AddButton("Kritik Stoktan Talep", Icons.Warning, CreateFromCriticalStockAsync,
            "Stoğu minimum seviyenin altına düşen ürünler için otomatik talep taslağı hazırlar.");
        AddButton("Yenile", Icons.Refresh, LoadDataAsync, shortcut: Keys.F5);
        AddButton("Excel'e Aktar", Icons.Excel, () => { _grid!.ExportToExcel(FindForm()!, "Talepler"); return Task.CompletedTask; });

        var statuses = new List<EnumItem> { new(-1, "Tüm durumlar") };
        statuses.AddRange(EnumTexts.Items<RequestStatus>());
        _statusFilter.Properties.DataSource = statuses;
        _statusFilter.Properties.ValueMember = nameof(EnumItem.Value);
        _statusFilter.Properties.DisplayMember = nameof(EnumItem.Text);
        _statusFilter.Properties.Columns.Add(new DevExpress.XtraEditors.Controls.LookUpColumnInfo(nameof(EnumItem.Text)));
        _statusFilter.Properties.ShowHeader = false;
        _statusFilter.Properties.ShowFooter = false;
        _statusFilter.EditValue = -1;
        _statusFilter.Width = 170;
        _statusFilter.EditValueChanged += async (_, _) => await RunAsync(LoadDataAsync);
        AddToolbarSeparator();
        AddToolbarControl(_statusFilter);

        (_grid, _view) = GridSetup.CreateReadOnlyGrid(emptyText: "Bu filtreye uyan talep yok. \"Yeni Talep\" ile yeni bir talep oluşturabilirsiniz.");
        _view.Text(nameof(PurchaseRequest.RequestNo), "Talep No", 110);
        _view.Date(nameof(PurchaseRequest.RequestDate), "Tarih");
        _view.Text(nameof(PurchaseRequest.Title), "Başlık", 260);
        _view.Text("Department.Name", "Departman", 150);
        _view.Text("Requester.FullName", "Talep Eden", 130);
        _view.Money(nameof(PurchaseRequest.EstimatedTotal), "Tahmini Tutar (₺)", sum: true, width: 130);
        _view.Date(nameof(PurchaseRequest.NeededByDate), "İhtiyaç Tarihi");
        _view.Text(nameof(PurchaseRequest.Status), "Durum", 130);
        _view.Text("ApprovedBy.FullName", "Onaylayan/Reddeden", 140);
        _view.ColorizeStatusColumn(nameof(PurchaseRequest.Status));
        _view.FocusedRowObjectChanged += (_, _) => ShowDetails();
        _view.DoubleClick += async (_, _) => await RunAsync(EditAsync);

        (_itemsGrid, _itemsView) = GridSetup.CreateReadOnlyGrid(showFindPanel: false, emptyText: "Kalemlerini görmek için listeden bir talep seçin.");
        _itemsView.Text("Product.Code", "Kod", 90);
        _itemsView.Text("Product.Name", "Ürün", 280);
        _itemsView.Number(nameof(PurchaseRequestItem.Quantity), "Miktar");
        _itemsView.Text("Product.Unit", "Birim", 70);
        _itemsView.Money("Product.EstimatedUnitPrice", "Tahmini Birim Fiyat");
        _itemsView.Money(nameof(PurchaseRequestItem.EstimatedLineTotal), "Tahmini Tutar", sum: true);
        _itemsView.Text(nameof(PurchaseRequestItem.Note), "Not", 200);

        var split = new SplitContainerControl
        {
            Dock = DockStyle.Fill,
            Horizontal = false
        }.UseRatio(0.55);
        split.Panel1.Controls.Add(_grid);

        var detailGroup = new GroupControl { Dock = DockStyle.Fill, Text = "Talep Detayı" };
        _detailInfo.Dock = DockStyle.Top;
        _detailInfo.AutoSizeMode = LabelAutoSizeMode.Vertical;
        _detailInfo.AllowHtmlString = true;
        BuildProgressBar();
        detailGroup.Controls.Add(_itemsGrid);
        detailGroup.Controls.Add(_detailInfo.WithMargin(new Padding(10, 2, 10, 4)));
        detailGroup.Controls.Add(_progress);
        split.Panel2.Controls.Add(detailGroup);

        Controls.Add(split);
        split.BringToFront();
    }

    public override string Caption => "Satın Alma Talepleri";
    public override string Description => "Departmanların satın alma talepleri ve onay süreci.";
    public override string IconKey => Icons.Request;

    private PurchaseRequestService Service => Get<PurchaseRequestService>();

    private Task<ProcureFlow.Business.Ai.AiRequestDraft> AiDrafter(string need)
        => Get<ProcureFlow.Business.Ai.AiAssistantService>().DraftRequestFromTextAsync(need);
    private PurchaseRequest? Selected => _view.Focused<PurchaseRequest>();

    protected override bool FocusEntity(int id) => _view.FocusEntity<PurchaseRequest>(id);

    public override async Task LoadDataAsync()
    {
        var focusedId = Selected?.Id;
        RequestStatus? status = _statusFilter.EditValue is RequestStatus s ? s : null;
        _grid.DataSource = await Service.GetListAsync(status);

        if (focusedId is not null)
        {
            for (var h = 0; h < _view.DataRowCount; h++)
                if (_view.GetRow(h) is PurchaseRequest r && r.Id == focusedId) { _view.FocusedRowHandle = h; break; }
        }
        ShowDetails();
    }

    // --------------------------------------------------------------- süreç çubuğu

    private static readonly string[] Steps = { "Taslak", "Onay", "Teklif", "Sipariş", "Tamamlandı" };

    private void BuildProgressBar()
    {
        _progress.Dock = DockStyle.Top;
        _progress.Height = 112;
        _progress.Padding = new Padding(24, 8, 24, 4);
        foreach (var step in Steps)
            _progress.Items.Add(new StepProgressBarItem(step));
    }

    /// <summary>Talebin süreçte nerede olduğunu adım çubuğunda gösterir; ret ve iptal açıklamada belirtilir.</summary>
    private void ShowProgress(PurchaseRequest? request)
    {
        _progress.Visible = request is not null;
        if (request is null) return;

        for (var i = 0; i < Steps.Length; i++)
        {
            _progress.Items[i].ContentBlock2.Caption = Steps[i];
            _progress.Items[i].ContentBlock2.Description = string.Empty;
        }
        _progress.Items[0].ContentBlock2.Description = request.RequestDate.ToString("dd.MM.yyyy");

        var approval = _progress.Items[1].ContentBlock2;
        (int index, string? note) = request.Status switch
        {
            RequestStatus.Taslak => (0, null),
            RequestStatus.OnayBekliyor => (1, "Onay bekleniyor"),
            RequestStatus.Onaylandi => (1, "Onaylandı"),
            RequestStatus.Reddedildi => (1, "Reddedildi"),
            RequestStatus.TeklifAsamasinda => (2, null),
            RequestStatus.SiparisVerildi => (3, null),
            RequestStatus.Tamamlandi => (4, null),
            RequestStatus.IptalEdildi => (0, null),
            _ => (0, null)
        };
        if (request.Status == RequestStatus.OnayBekliyor && Service.GetPendingLevel(request) is { } pending)
        {
            var total = Service.GetRequiredLevels(request).Count;
            approval.Description = total > 1 ? $"İmza {pending.Level - 1}/{total} · {pending.Name} bekleniyor" : $"{pending.Name} bekleniyor";
        }
        else if (note is not null)
            approval.Description = request.ApprovedAt is { } at && request.Status != RequestStatus.OnayBekliyor
                ? $"{note} · {at:dd.MM.yyyy}"
                : note;
        else if (request.ApprovedAt is { } approvedAt)
            approval.Description = approvedAt.ToString("dd.MM.yyyy");

        if (request.Status == RequestStatus.IptalEdildi)
            _progress.Items[0].ContentBlock2.Description = "İptal edildi";

        _progress.SelectedItemIndex = index;
    }

    private void ShowDetails()
    {
        var request = Selected;
        ShowProgress(request);
        _itemsGrid.DataSource = request?.Items.ToList();
        var lines = new List<string>();
        if (request is not null)
        {
            if (ApprovalChainText(request) is { } chain) lines.Add(chain);
            if (request.Status == RequestStatus.Reddedildi)
                lines.Add($"<color={Hex(StatusColors.Red)}>Ret gerekçesi: {Html(request.RejectionReason)}</color>");
            else if (request.Description is { Length: > 0 } d)
                lines.Add($"Açıklama: {Html(d)}");
        }
        _detailInfo.Text = string.Join("<br>", lines);
        UpdateButtons(request);
    }

    /// <summary>
    /// "Onay zinciri: ✓ Departman Yöneticisi (Ayşe K., 05.12) → ○ Genel Müdür" biçiminde,
    /// tutarın gerektirdiği imza seviyelerini ve kimin ne zaman imzaladığını gösterir.
    /// </summary>
    private string? ApprovalChainText(PurchaseRequest request)
    {
        if (request.Status is RequestStatus.Taslak or RequestStatus.IptalEdildi) return null;
        var levels = Service.GetRequiredLevels(request);
        var signed = request.ActiveApprovals.ToDictionary(a => a.Level);
        if (request.Status != RequestStatus.OnayBekliyor && signed.Count == 0) return null; // eski kayıtlar: imza ayrıntısı yok

        var parts = levels.Select(level => signed.TryGetValue(level.Level, out var a)
            ? $"<color={Hex(StatusColors.Green)}>✓</color> {level.Name} <color={Hex(StatusColors.Muted)}>({Html(a.Approver?.FullName)}, {a.ApprovedAt:dd.MM HH:mm})</color>"
            : request.Status == RequestStatus.OnayBekliyor
                ? $"<color={Hex(StatusColors.Orange)}>○</color> {level.Name} <color={Hex(StatusColors.Muted)}>(bekleniyor)</color>"
                : $"<color={Hex(StatusColors.Muted)}>○ {level.Name}</color>");
        return "<b>Onay zinciri:</b>  " + string.Join("  →  ", parts);
    }

    private static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
    private static string Html(string? text) => (text ?? string.Empty).Replace("<", "‹").Replace(">", "›");

    private void UpdateButtons(PurchaseRequest? r)
    {
        var user = Session.CurrentUser;
        bool canApprove = user?.CanApproveRequests == true;
        bool owner = r is not null && user is not null && r.RequesterId == user.Id;

        // Onay/ret yalnızca zincirde sıradaki seviyede imza yetkisi olana açılır.
        bool canSign = canApprove && r is { Status: RequestStatus.OnayBekliyor }
                       && Service.GetPendingLevel(r) is { } pending && pending.CanApprove(user!, r, out _);

        _edit.Enabled = r is { Status: RequestStatus.Taslak or RequestStatus.Reddedildi } && (owner || canApprove);
        _submit.Enabled = r is { Status: RequestStatus.Taslak or RequestStatus.Reddedildi } && (owner || canApprove);
        _approve.Enabled = canSign;
        _reject.Enabled = canSign;
        _cancel.Enabled = r is not null && PurchaseRequestService.CanTransition(r.Status, RequestStatus.IptalEdildi) && (owner || canApprove);
    }

    private async Task NewRequestAsync(IEnumerable<PurchaseRequestItem>? suggested = null)
    {
        var user = Session.RequireUser();
        var products = await Get<ProductService>().GetAllAsync();
        var budget = await Get<BudgetService>().GetStatusAsync(user.DepartmentId);

        using var form = new PurchaseRequestEditForm(Service, products, budget, suggestedItems: suggested, aiDrafter: AiDrafter);
        if (form.ShowDialog(FindForm()) == DialogResult.OK)
            await LoadDataAsync();
    }

    private async Task EditAsync()
    {
        if (Selected is not { } row || !_edit.Enabled) return;
        var request = await Service.GetDetailAsync(row.Id);
        var products = await Get<ProductService>().GetAllAsync();
        var budget = await Get<BudgetService>().GetStatusAsync(request.DepartmentId);

        using var form = new PurchaseRequestEditForm(Service, products, budget, request, aiDrafter: AiDrafter);
        form.ShowDialog(FindForm());
        await LoadDataAsync();
    }

    private async Task SubmitAsync()
    {
        if (Selected is not { } r) return;
        await Service.SubmitForApprovalAsync(r.Id);
        await LoadDataAsync();
        Messages.Toast(FindForm(), $"{r.RequestNo} onaya gönderildi.");
    }

    private async Task ApproveAsync()
    {
        if (Selected is not { } r) return;
        var budget = await Get<BudgetService>().GetStatusAsync(r.DepartmentId);
        var levels = Service.GetRequiredLevels(r);
        var chain = levels.Count > 1
            ? $"\nBu tutar {levels.Count} seviye onay gerektiriyor: {string.Join(" → ", levels.Select(l => l.Name))}.\n"
            : string.Empty;
        if (!Messages.Confirm(FindForm(),
                $"{r.RequestNo} numaralı talep onaylansın mı?\n\nTalep tutarı: {r.EstimatedTotal:N2} ₺\n" +
                $"Departmanın kalan bütçesi: {budget.Remaining:N2} ₺ (kullanım %{budget.UsagePercent})\n" + chain))
            return;

        var decision = await Service.ApproveAsync(r.Id);
        await LoadDataAsync();
        if (decision.Outcome == ProcureFlow.Business.Approvals.ApprovalOutcome.Forwarded)
            Messages.Toast(FindForm(), decision.Message, $"{r.RequestNo} üst onaya iletildi");
        else
            Messages.Toast(FindForm(), $"{r.RequestNo} onaylandı.");
    }

    private async Task RejectAsync()
    {
        if (Selected is not { } r) return;
        var reason = XtraInputBox.Show(FindForm(), "Ret gerekçesini yazın:", $"{r.RequestNo} - Talebi Reddet", string.Empty);
        if (reason is null) return;

        await Service.RejectAsync(r.Id, reason);
        await LoadDataAsync();
        Messages.Toast(FindForm(), $"{r.RequestNo} reddedildi.", "Talep reddedildi");
    }

    private async Task CancelAsync()
    {
        if (Selected is not { } r) return;
        if (!Messages.Confirm(FindForm(), $"{r.RequestNo} numaralı talep iptal edilsin mi? Bu işlem geri alınamaz.")) return;
        await Service.CancelAsync(r.Id);
        await LoadDataAsync();
        Messages.Toast(FindForm(), $"{r.RequestNo} iptal edildi.", "Talep iptal edildi");
    }

    private async Task CreateFromCriticalStockAsync()
    {
        var suggestions = await Service.SuggestItemsForCriticalStockAsync();
        if (suggestions.Count == 0)
        {
            Messages.Info(FindForm(), "Kritik stok seviyesinin altında ürün bulunmuyor.");
            return;
        }
        await NewRequestAsync(suggestions);
    }
}
