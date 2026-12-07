using DevExpress.XtraBars;
using DevExpress.XtraBars.FluentDesignSystem;
using DevExpress.XtraBars.Navigation;
using DevExpress.XtraEditors;
using Microsoft.Extensions.DependencyInjection;
using ProcureFlow.Business.Common;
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
    }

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
        };
        Shown += (_, _) => OpenModule(typeof(DashboardModule));
    }

    // --------------------------------------------------------------- başlık çubuğu

    private void BuildTitleBar()
    {
        var user = _session.RequireUser();
        _titleBar.FluentDesignForm = this;

        var userItem = new BarStaticItem
        {
            Caption = $"{user.FullName}  ·  {EnumTexts.Get(user.Role)}",
            Alignment = BarItemLinkAlignment.Right
        };
        userItem.ImageOptions.SvgImage = Icons.Get(Icons.User);
        userItem.ImageOptions.SvgImageSize = new Size(16, 16);
        userItem.PaintStyle = BarItemPaintStyle.CaptionGlyph;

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

        _titleBar.Items.AddRange(new BarItem[] { userItem, _themeButton, logout });
        // Sağa hizalı öğeler sağdan sola dizilir: ekranda "kullanıcı · tema · çıkış" sırası için tersten eklenir.
        _titleBar.TitleItemLinks.Add(logout);
        _titleBar.TitleItemLinks.Add(_themeButton);
        _titleBar.TitleItemLinks.Add(userItem);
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

        if (isAdmin)
        {
            var organization = Group("Organizasyon");
            organization.Elements.Add(Item<DepartmentsModule>("Departmanlar", Icons.Department));
            organization.Elements.Add(Item<EmployeesModule>("Personel", Icons.Employee));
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

    private async void ShowAiPanel(string title, string provider, Func<CancellationToken, Task<string>> generate)
    {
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
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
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
