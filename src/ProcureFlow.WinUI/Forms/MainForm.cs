using DevExpress.XtraBars;
using DevExpress.XtraBars.FluentDesignSystem;
using DevExpress.XtraBars.Navigation;
using DevExpress.XtraEditors;
using Microsoft.Extensions.DependencyInjection;
using ProcureFlow.Business.Common;
using ProcureFlow.Business.Services;
using ProcureFlow.Entities.Enums;
using ProcureFlow.WinUI.Infrastructure;
using ProcureFlow.WinUI.Modules;

namespace ProcureFlow.WinUI.Forms;

/// <summary>
/// Windows 11 (Fluent) tasarımlı ana pencere: solda daraltılabilir gezinme menüsü, üstte sayfa başlığı,
/// sağda gerektiğinde açılan yapay zeka paneli. Her ekran kendi DI kapsamıyla bir kez oluşturulur ve
/// yeniden seçildiğinde verileri tazelenerek gösterilir.
/// </summary>
public class MainForm : FluentDesignForm
{
    private readonly IServiceProvider _root;
    private readonly UserSession _session;
    private readonly FluentDesignFormControl _titleBar = new();
    private readonly AccordionControl _menu = new();
    private readonly FluentDesignFormContainer _container = new();
    private readonly PanelControl _host = new() { Dock = DockStyle.Fill, BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder };
    private readonly LabelControl _pageTitle = new();
    private readonly LabelControl _pageDescription = new();
    private readonly PanelControl _aiPanel = new() { Dock = DockStyle.Right, Width = 460, Visible = false };
    private readonly AiResultView _aiView = new() { Dock = DockStyle.Fill };
    private readonly PanelControl _notifyPanel = new() { Dock = DockStyle.Right, Width = 440, Visible = false };
    private readonly NotificationsView _notifyView = new() { Dock = DockStyle.Fill };
    private readonly System.Windows.Forms.Timer _notifyTimer = new() { Interval = 120_000 };
    private BarButtonItem? _bellButton;
    private readonly Dictionary<Type, (ModuleBase Module, IServiceScope Scope)> _modules = new();
    private readonly Dictionary<Type, AccordionControlElement> _menuItems = new();
    private BarButtonItem? _themeButton;
    private ModuleBase? _current;

    public bool LogoutRequested { get; private set; }

    public MainForm(IServiceProvider root, UserSession session)
    {
        _root = root;
        _session = session;
        BuildUi();
        Messages.ConcurrencyConflict += OnConcurrencyConflict;
    }

    private void OnConcurrencyConflict() => _ = _current?.RefreshAsync();

    private void BuildUi()
    {
        Text = "ProcureFlow";
        IconOptions.SvgImage = Icons.Get(Icons.Order);
        WindowState = FormWindowState.Maximized;
        MinimumSize = new Size(1180, 720);
        KeyPreview = true;

        // Sağ panel ve sayfa başlığı içerik kabının içinde; menü solda, başlık çubuğu en üstte.
        _container.Dock = DockStyle.Fill;
        _container.Controls.Add(_host);
        _container.Controls.Add(BuildAiPanel());
        _container.Controls.Add(BuildNotificationPanel());
        _container.Controls.Add(BuildPageHeader());

        BuildMenu();
        BuildTitleBar();

        Controls.Add(_container);
        Controls.Add(_menu);
        Controls.Add(_titleBar);
        FluentDesignFormControl = _titleBar;
        NavigationControl = _menu;
        ControlContainer = _container;

        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape && _aiPanel.Visible) { HideAiPanel(); e.Handled = true; }
            else if (e.KeyCode == Keys.Escape && _notifyPanel.Visible) { _notifyPanel.Visible = false; e.Handled = true; }
        };
        Shown += async (_, _) =>
        {
            OpenModule(typeof(DashboardModule));
            await RefreshNotificationsAsync();
            _notifyTimer.Start();
        };
        // Bildirim sayısı iki dakikada bir arka planda tazelenir.
        _notifyTimer.Tick += async (_, _) => await RefreshNotificationsAsync();
    }

    // --------------------------------------------------------------- başlık çubuğu

    private void BuildTitleBar()
    {
        var user = _session.RequireUser();
        _titleBar.FluentDesignForm = this;

        var userItem = new BarButtonItem
        {
            Caption = $"{user.FullName}  ·  {EnumTexts.Get(user.Role)}",
            Alignment = BarItemLinkAlignment.Right,
            Hint = "Profil bilgileri ve parola değiştirme"
        };
        userItem.ImageOptions.SvgImage = Icons.Get(Icons.User);
        userItem.ImageOptions.SvgImageSize = new Size(16, 16);
        userItem.PaintStyle = BarItemPaintStyle.CaptionGlyph;
        userItem.ItemClick += (_, _) =>
        {
            using var scope = _root.CreateScope();
            using var profile = new ProfileForm(scope.ServiceProvider.GetRequiredService<EmployeeService>(), _session);
            profile.ShowDialog(this);
        };

        _bellButton = new BarButtonItem { Caption = "Bildirimler", Alignment = BarItemLinkAlignment.Right, PaintStyle = BarItemPaintStyle.CaptionGlyph };
        _bellButton.ImageOptions.SvgImage = Icons.Get(Icons.Bell);
        _bellButton.ImageOptions.SvgImageSize = new Size(16, 16);
        _bellButton.Hint = "Onay bekleyen talepler, vadesi yaklaşan faturalar, geciken siparişler ve kritik stok";
        _bellButton.ItemClick += async (_, _) => await ToggleNotificationsAsync();

        _themeButton = new BarButtonItem { Alignment = BarItemLinkAlignment.Right, PaintStyle = BarItemPaintStyle.CaptionGlyph };
        _themeButton.ImageOptions.SvgImageSize = new Size(16, 16);
        _themeButton.ItemClick += (_, _) => { UiSettings.Current.ToggleTheme(); UpdateThemeCaption(); };
        UpdateThemeCaption();

        var logout = new BarButtonItem { Caption = "Çıkış", Alignment = BarItemLinkAlignment.Right, PaintStyle = BarItemPaintStyle.CaptionGlyph };
        logout.ImageOptions.SvgImage = Icons.Get(Icons.Logout);
        logout.ImageOptions.SvgImageSize = new Size(16, 16);
        logout.ItemClick += (_, _) =>
        {
            if (!Messages.Confirm(this, "Oturumu kapatmak istiyor musunuz?")) return;
            LogoutRequested = true;
            Close();
        };

        var askAi = new BarButtonItem { Caption = "Yapay Zekaya Sor", Alignment = BarItemLinkAlignment.Right, PaintStyle = BarItemPaintStyle.CaptionGlyph };
        askAi.ImageOptions.SvgImage = Icons.Get(Icons.Ai);
        askAi.ImageOptions.SvgImageSize = new Size(16, 16);
        askAi.Hint = "Satın alma verileriniz hakkında Türkçe soru sorun (ör. \"Bütçesini aşma riski olan departman var mı?\")";
        askAi.ItemClick += (_, _) => AskAi();

        _titleBar.Items.AddRange(new BarItem[] { askAi, _bellButton, userItem, _themeButton, logout });
        // Sağa hizalı öğeler sağdan sola dizilir: ekranda "bildirim · kullanıcı · tema · çıkış" sırası için tersten eklenir.
        _titleBar.TitleItemLinks.Add(logout);
        _titleBar.TitleItemLinks.Add(_themeButton);
        _titleBar.TitleItemLinks.Add(userItem);
        _titleBar.TitleItemLinks.Add(_bellButton);
        _titleBar.TitleItemLinks.Add(askAi);
    }

    private void UpdateThemeCaption()
    {
        if (_themeButton is null) return;
        _themeButton.Caption = UiSettings.Current.DarkMode ? "Açık Tema" : "Koyu Tema";
        _themeButton.ImageOptions.SvgImage = Icons.Get(UiSettings.Current.DarkMode ? Icons.Sun : Icons.Moon);
        _themeButton.Hint = "Açık ve koyu görünüm arasında geçiş yapar; seçim bir sonraki açılışta da hatırlanır.";
    }

    // --------------------------------------------------------------- gezinme menüsü

    private void BuildMenu()
    {
        bool isBuyer = _session.IsInRole(UserRole.SatinAlmaUzmani, UserRole.Yonetici);
        bool isAdmin = _session.IsInRole(UserRole.Yonetici);

        _menu.Dock = DockStyle.Left;
        _menu.ViewType = AccordionControlViewType.Standard;
        _menu.OptionsMinimizing.AllowMinimizeMode = DevExpress.Utils.DefaultBoolean.True;
        _menu.AllowItemSelection = true;
        _menu.ShowFilterControl = ShowFilterControl.Never;
        _menu.Width = 290;
        _menu.ScrollBarMode = ScrollBarMode.Touch;
        _menu.ElementClick += (_, e) =>
        {
            if (e.Element.Tag is Type moduleType) OpenModule(moduleType);
        };

        var overview = Group("Genel Bakış");
        overview.Elements.Add(Item<DashboardModule>("Gösterge Paneli", Icons.Dashboard));

        var procurement = Group("Satın Alma");
        procurement.Elements.Add(Item<PurchaseRequestsModule>("Satın Alma Talepleri", Icons.Request));
        if (isBuyer)
        {
            procurement.Elements.Add(Item<QuotationsModule>("Teklif Karşılaştırma", Icons.Quotation));
            procurement.Elements.Add(Item<PurchaseOrdersModule>("Siparişler", Icons.Order));
            procurement.Elements.Add(Item<InvoicesModule>("Faturalar", Icons.Invoice));
        }

        var definitions = Group("Tanımlar");
        definitions.Elements.Add(Item<SuppliersModule>("Tedarikçiler", Icons.Supplier));
        definitions.Elements.Add(Item<ProductsModule>("Ürünler", Icons.Product));
        definitions.Elements.Add(Item<CategoriesModule>("Kategoriler", Icons.Category));

        _menu.Elements.AddRange(new[] { overview, procurement, definitions });

        // Analiz: bütçe (yönetici, departman yöneticisi, satın alma) ve tedarikçi performansı (satın alma).
        if (isBuyer || _session.IsInRole(UserRole.DepartmanYoneticisi))
        {
            var analysis = Group("Analiz");
            analysis.Elements.Add(Item<BudgetModule>("Bütçe Yönetimi", Icons.Budget));
            if (isBuyer) analysis.Elements.Add(Item<SupplierScorecardModule>("Tedarikçi Performansı", Icons.Scorecard));
            _menu.Elements.Add(analysis);
        }

        if (isAdmin)
        {
            var organization = Group("Organizasyon");
            organization.Elements.Add(Item<DepartmentsModule>("Departmanlar", Icons.Department));
            organization.Elements.Add(Item<EmployeesModule>("Personel", Icons.Employee));
            organization.Elements.Add(Item<AuditLogModule>("Hareket Geçmişi", Icons.History));
            organization.Elements.Add(Item<BackupModule>("Yedekleme", Icons.Save));
            _menu.Elements.Add(organization);
        }
    }

    private static AccordionControlElement Group(string text)
        => new(ElementStyle.Group) { Text = text, Expanded = true };

    private AccordionControlElement Item<TModule>(string text, string iconKey) where TModule : ModuleBase
    {
        var element = new AccordionControlElement(ElementStyle.Item) { Text = text, Tag = typeof(TModule) };
        element.ImageOptions.SvgImage = Icons.Get(iconKey);
        element.ImageOptions.SvgImageSize = new Size(20, 20);
        _menuItems[typeof(TModule)] = element;
        return element;
    }

    // --------------------------------------------------------------- sayfa başlığı ve yapay zeka paneli

    private Control BuildPageHeader()
    {
        var header = new PanelControl
        {
            Dock = DockStyle.Top,
            Height = 96,
            BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder,
            Padding = new Padding(18, 14, 18, 0)
        };

        _pageTitle.Dock = DockStyle.Top;
        _pageTitle.AutoSizeMode = LabelAutoSizeMode.Vertical;
        _pageTitle.Appearance.Font = new Font("Segoe UI Semibold", 18f);

        _pageDescription.Dock = DockStyle.Top;
        _pageDescription.AutoSizeMode = LabelAutoSizeMode.Vertical;
        _pageDescription.Appearance.BindForeColor(() => StatusColors.Muted);

        var date = new LabelControl
        {
            Dock = DockStyle.Right,
            AutoSizeMode = LabelAutoSizeMode.Horizontal,
            Text = DateTime.Today.ToString("dd MMMM yyyy, dddd")
        };
        date.Appearance.BindForeColor(() => StatusColors.Muted);

        header.Controls.Add(_pageDescription);
        header.Controls.Add(_pageTitle);
        header.Controls.Add(date);
        return header;
    }

    private Control BuildAiPanel()
    {
        _aiPanel.Padding = new Padding(1, 0, 0, 0);
        _aiPanel.Controls.Add(_aiView);
        _aiView.CloseRequested += HideAiPanel;
        return _aiPanel;
    }

    private Control BuildNotificationPanel()
    {
        _notifyPanel.Padding = new Padding(1, 0, 0, 0);
        _notifyPanel.Controls.Add(_notifyView);
        _notifyView.CloseRequested += () => _notifyPanel.Visible = false;
        _notifyView.NotificationClicked += Navigate;
        return _notifyPanel;
    }

    /// <summary>Bildirimleri yeniden sorgular, başlık çubuğundaki sayacı ve açıksa paneli günceller.</summary>
    private async Task RefreshNotificationsAsync()
    {
        if (_bellButton is null || IsDisposed) return;
        try
        {
            using var scope = _root.CreateScope();
            var items = await scope.ServiceProvider.GetRequiredService<ProcureFlow.Business.Notifications.NotificationService>().GetAsync();
            var urgent = items.Count(n => n.Severity >= ProcureFlow.Business.Notifications.NotificationSeverity.Warning);
            _bellButton.Caption = urgent > 0 ? $"Bildirimler ({urgent})" : "Bildirimler";
            _bellButton.ItemAppearance.Normal.ForeColor = urgent > 0 ? StatusColors.Red : Color.Empty;
            _bellButton.ItemAppearance.Normal.Options.UseForeColor = urgent > 0;
            _notifyView.SetItems(items);
        }
        catch (Exception ex)
        {
            // Bildirim alınamaması uygulamayı durdurmamalı; ayrıntı günlük dosyasına yazılır.
            ErrorLog.Write(ex);
        }
    }

    private async Task ToggleNotificationsAsync()
    {
        if (_notifyPanel.Visible) { _notifyPanel.Visible = false; return; }
        if (_aiPanel.Visible) HideAiPanel();
        _notifyPanel.Visible = true;
        await RefreshNotificationsAsync();
    }

    /// <summary>Bildirimin işaret ettiği ekranı açar ve ilgili kaydı seçer.</summary>
    private void Navigate(ProcureFlow.Business.Notifications.Notification notification)
    {
        var moduleType = notification.Target switch
        {
            ProcureFlow.Business.Notifications.NotificationTarget.PurchaseRequests => typeof(PurchaseRequestsModule),
            ProcureFlow.Business.Notifications.NotificationTarget.Quotations => typeof(QuotationsModule),
            ProcureFlow.Business.Notifications.NotificationTarget.PurchaseOrders => typeof(PurchaseOrdersModule),
            ProcureFlow.Business.Notifications.NotificationTarget.Invoices => typeof(InvoicesModule),
            ProcureFlow.Business.Notifications.NotificationTarget.Budgets => typeof(BudgetModule),
            ProcureFlow.Business.Notifications.NotificationTarget.Suppliers => typeof(SupplierScorecardModule),
            _ => typeof(ProductsModule)
        };
        OpenModule(moduleType);
        if (notification.EntityId is { } id && _current?.GetType() == moduleType) _current.ShowEntity(id);
        _notifyPanel.Visible = false;
    }

    /// <summary>Doğal dille soru: soru penceresi, ardından cevap sağ panelde (dayandığı verilerle birlikte).</summary>
    private void AskAi()
    {
        IReadOnlyList<string> examples;
        bool configured;
        string provider;
        using (var scope = _root.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<ProcureFlow.Business.Ai.AiQuestionService>();
            (examples, configured, provider) = (service.ExampleQuestions, service.IsConfigured, service.ProviderName);
        }

        using var dialog = new AskAiForm(examples, configured);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var question = dialog.Question;
        ShowAiPanel(question, provider, async ct =>
        {
            using var scope = _root.CreateScope();
            var answer = await scope.ServiceProvider.GetRequiredService<ProcureFlow.Business.Ai.AiQuestionService>().AskAsync(question, ct);
            return answer.UsedData.Count == 0
                ? answer.Answer
                : answer.Answer + "\n\n## Kullanılan veriler\n" + string.Join("\n", answer.UsedData.Select(d => "- " + d));
        });
    }

    private async void ShowAiPanel(string title, string provider, Func<CancellationToken, Task<string>> generate)
    {
        _notifyPanel.Visible = false;
        _aiPanel.Visible = true;
        await _aiView.ShowAsync(title, provider, generate);
    }

    private void HideAiPanel()
    {
        _aiView.Cancel();
        _aiPanel.Visible = false;
    }

    // --------------------------------------------------------------- ekranlar

    /// <summary>Ekranı açar; daha önce açıldıysa verilerini tazeleyip öne getirir.</summary>
    public void OpenModule<TModule>() where TModule : ModuleBase => OpenModule(typeof(TModule));

    private void OpenModule(Type moduleType)
    {
        if (_current?.GetType() == moduleType) return;

        if (!_modules.TryGetValue(moduleType, out var entry))
        {
            var scope = _root.CreateScope();
            try
            {
                var module = (ModuleBase)ActivatorUtilities.CreateInstance(scope.ServiceProvider, moduleType);
                module.OpenModuleRequested += OpenModule;
                module.AiPanelRequested += ShowAiPanel;
                module.Visible = false;
                _host.Controls.Add(module);
                entry = (module, scope);
                _modules[moduleType] = entry;
            }
            catch (Exception ex)
            {
                scope.Dispose();
                Messages.ShowError(this, ex);
                return;
            }
        }
        else
        {
            _ = entry.Module.RefreshAsync();
        }

        if (_current is not null) _current.Visible = false;
        _current = entry.Module;
        _current.Visible = true;
        _current.BringToFront();

        _pageTitle.Text = _current.Caption;
        _pageDescription.Text = _current.Description;
        if (_menuItems.TryGetValue(moduleType, out var element))
            _menu.SelectedElement = element;

        // Başka ekranda yapılan işlemler (onay, ödeme...) bildirim sayısını değiştirmiş olabilir.
        _ = RefreshNotificationsAsync();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        Messages.ConcurrencyConflict -= OnConcurrencyConflict;
        _notifyTimer.Dispose();
        _aiView.Cancel();
        foreach (var (module, scope) in _modules.Values)
        {
            module.Dispose();
            scope.Dispose();
        }
        _modules.Clear();
        base.OnFormClosed(e);
    }
}
