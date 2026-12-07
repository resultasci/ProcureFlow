using DevExpress.XtraBars;
using DevExpress.XtraBars.Docking2010;
using DevExpress.XtraBars.Docking2010.Views;
using DevExpress.XtraBars.Docking2010.Views.Tabbed;
using DevExpress.XtraBars.Ribbon;
using DevExpress.XtraEditors;
using Microsoft.Extensions.DependencyInjection;
using ProcureFlow.Business.Common;
using ProcureFlow.Entities.Enums;
using ProcureFlow.WinUI.Infrastructure;
using ProcureFlow.WinUI.Modules;

namespace ProcureFlow.WinUI.Forms;

/// <summary>Ribbon menülü ana pencere. Her ekran kendi DI kapsamıyla ayrı bir sekmede açılır.</summary>
public class MainForm : RibbonForm
{
    private readonly IServiceProvider _root;
    private readonly UserSession _session;
    private readonly RibbonControl _ribbon = new();
    private readonly TabbedView _tabs = new();
    private readonly Dictionary<Control, IServiceScope> _scopes = new();

    public bool LogoutRequested { get; private set; }

    public MainForm(IServiceProvider root, UserSession session)
    {
        _root = root;
        _session = session;
        BuildUi();
    }

    private void BuildUi()
    {
        Text = "ProcureFlow - Satın Alma ve Tedarikçi Yönetim Sistemi";
        IconOptions.SvgImage = Icons.Get(Icons.Order);
        WindowState = FormWindowState.Maximized;
        MinimumSize = new Size(1100, 700);

        var host = new XtraUserControl { Dock = DockStyle.Fill };
        Controls.Add(host);

        _ribbon.ShowApplicationButton = DevExpress.Utils.DefaultBoolean.False;
        _ribbon.ShowToolbarCustomizeItem = false;
        _ribbon.ToolbarLocation = RibbonQuickAccessToolbarLocation.Hidden;
        _ribbon.RibbonStyle = RibbonControlStyle.Office2019;
        Controls.Add(_ribbon);
        Ribbon = _ribbon;

        var status = new RibbonStatusBar { Ribbon = _ribbon };
        Controls.Add(status);
        StatusBar = status;
        host.BringToFront();

        var documents = new DocumentManager { ContainerControl = host, View = _tabs, MenuManager = _ribbon };
        _tabs.DocumentClosed += OnDocumentClosed;
        _tabs.DocumentProperties.AllowFloat = false;

        BuildRibbon();
        BuildStatusBar(status);

        Shown += (_, _) => OpenModule<DashboardModule>();
    }

    private void BuildRibbon()
    {
        var user = _session.RequireUser();
        bool isBuyer = _session.IsInRole(UserRole.SatinAlmaUzmani, UserRole.Yonetici);
        bool isAdmin = _session.IsInRole(UserRole.Yonetici);

        var home = new RibbonPage("Ana Sayfa");
        var overview = new RibbonPageGroup("Genel Bakış");
        overview.ItemLinks.Add(Button("Gösterge Paneli", Icons.Dashboard, OpenModule<DashboardModule>));
        home.Groups.Add(overview);

        var procurement = new RibbonPageGroup("Satın Alma Süreci");
        procurement.ItemLinks.Add(Button("Satın Alma Talepleri", Icons.Request, OpenModule<PurchaseRequestsModule>));
        if (isBuyer)
        {
            procurement.ItemLinks.Add(Button("Teklif Karşılaştırma", Icons.Quotation, OpenModule<QuotationsModule>));
            procurement.ItemLinks.Add(Button("Siparişler", Icons.Order, OpenModule<PurchaseOrdersModule>));
            procurement.ItemLinks.Add(Button("Faturalar", Icons.Invoice, OpenModule<InvoicesModule>));
        }
        home.Groups.Add(procurement);
        _ribbon.Pages.Add(home);

        var definitions = new RibbonPage("Tanımlar");
        var catalog = new RibbonPageGroup("Katalog");
        catalog.ItemLinks.Add(Button("Tedarikçiler", Icons.Supplier, OpenModule<SuppliersModule>));
        catalog.ItemLinks.Add(Button("Ürünler", Icons.Product, OpenModule<ProductsModule>));
        catalog.ItemLinks.Add(Button("Kategoriler", Icons.Category, OpenModule<CategoriesModule>));
        definitions.Groups.Add(catalog);

        if (isAdmin)
        {
            var organization = new RibbonPageGroup("Organizasyon");
            organization.ItemLinks.Add(Button("Departmanlar", Icons.Department, OpenModule<DepartmentsModule>));
            organization.ItemLinks.Add(Button("Personel", Icons.Employee, OpenModule<EmployeesModule>));
            definitions.Groups.Add(organization);
        }
        _ribbon.Pages.Add(definitions);

        var view = new RibbonPage("Görünüm");
        var theme = new RibbonPageGroup("Tema");
        var skins = new SkinRibbonGalleryBarItem(_ribbon.Manager);
        theme.ItemLinks.Add(skins);
        view.Groups.Add(theme);

        var session = new RibbonPageGroup($"Oturum: {user.FullName}");
        session.ItemLinks.Add(Button("Oturumu Kapat", Icons.Logout, () =>
        {
            if (!Messages.Confirm(this, "Oturumu kapatmak istiyor musunuz?")) return;
            LogoutRequested = true;
            Close();
        }));
        view.Groups.Add(session);
        _ribbon.Pages.Add(view);
    }

    private void BuildStatusBar(RibbonStatusBar status)
    {
        var user = _session.RequireUser();
        var userItem = new BarStaticItem { Caption = $"{user.FullName}  •  {EnumTexts.Get(user.Role)}  •  {user.Department?.Name}" };
        userItem.ImageOptions.SvgImage = Icons.Get(Icons.User);
        userItem.ImageOptions.SvgImageSize = new Size(16, 16);
        _ribbon.Items.Add(userItem);
        status.ItemLinks.Add(userItem);

        var date = new BarStaticItem { Caption = DateTime.Today.ToString("dd MMMM yyyy, dddd") };
        _ribbon.Items.Add(date);
        status.ItemLinks.Add(date).BeginGroup = true;
    }

    private BarButtonItem Button(string caption, string iconKey, Action onClick)
    {
        var item = new BarButtonItem(_ribbon.Manager, caption) { RibbonStyle = RibbonItemStyles.Large };
        item.ImageOptions.SvgImage = Icons.Get(iconKey);
        item.ItemClick += (_, _) => onClick();
        return item;
    }

    /// <summary>Ekranı açar; zaten açıksa o sekmeye geçer.</summary>
    public void OpenModule<TModule>() where TModule : ModuleBase
    {
        var existing = _tabs.Documents.FirstOrDefault(d => d.Control is TModule);
        if (existing is not null)
        {
            _tabs.Controller.Activate(existing);
            return;
        }

        var scope = _root.CreateScope();
        try
        {
            var module = ActivatorUtilities.CreateInstance<TModule>(scope.ServiceProvider);
            _scopes[module] = scope;
            module.OpenModuleRequested += OpenModuleByType;

            var document = _tabs.AddDocument(module);
            document.Caption = module.Caption;
            document.ImageOptions.SvgImage = Icons.Get(module.IconKey);
            document.ImageOptions.SvgImageSize = new Size(16, 16);
            _tabs.Controller.Activate(document);
        }
        catch (Exception ex)
        {
            scope.Dispose();
            Messages.ShowError(this, ex);
        }
    }

    private void OpenModuleByType(Type moduleType)
    {
        var method = typeof(MainForm).GetMethod(nameof(OpenModule))!.MakeGenericMethod(moduleType);
        method.Invoke(this, null);
    }

    private void OnDocumentClosed(object? sender, DocumentEventArgs e)
    {
        if (e.Document.Control is { } control && _scopes.Remove(control, out var scope))
        {
            control.Dispose();
            scope.Dispose();
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        foreach (var scope in _scopes.Values) scope.Dispose();
        _scopes.Clear();
        base.OnFormClosed(e);
    }
}
