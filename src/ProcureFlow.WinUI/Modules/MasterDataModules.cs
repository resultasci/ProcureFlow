using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraEditors.Repository;
using DevExpress.XtraGrid.Views.Grid;
using Microsoft.Extensions.DependencyInjection;
using ProcureFlow.Business.Import;
using ProcureFlow.Business.Services;
using ProcureFlow.Entities.Catalog;
using ProcureFlow.Entities.Enums;
using ProcureFlow.Entities.Organization;
using ProcureFlow.Entities.Suppliers;
using ProcureFlow.WinUI.Infrastructure;
using ProcureFlow.WinUI.Forms;

namespace ProcureFlow.WinUI.Modules;

// ================================================================== Kategoriler

public class CategoriesModule : CrudModuleBase<Category, CategoryService>
{
    public CategoriesModule(IServiceProvider services) : base(services) { }

    public override string Caption => "Kategoriler";
    public override string Description => "Ürün kategorileri; tedarikçiler bu kategorilerle eşleştirilir.";
    public override string IconKey => Icons.Category;
    protected override string EntityName => "kategori";

    protected override void ConfigureColumns(GridView view)
    {
        view.Text(nameof(Category.Name), "Kategori", 220);
        view.Text(nameof(Category.Description), "Açıklama", 400);
    }

    protected override Category CreateNew() => new();

    protected override Task<EntityEditForm<Category>> CreateEditorAsync(Category entity, bool isNew)
        => Task.FromResult<EntityEditForm<Category>>(new CategoryEditForm(entity, isNew ? "Yeni Kategori" : "Kategori Düzenle", e => SaveAsync(e, isNew)));

    private sealed class CategoryEditForm : EntityEditForm<Category>
    {
        public CategoryEditForm(Category e, string title, Func<Category, Task> save) : base(e, title, save, 480, 230) { }

        protected override void BuildEditors()
        {
            AddText("Kategori adı", nameof(Category.Name), 100);
            AddMemo("Açıklama", nameof(Category.Description), 500);
        }
    }
}

// ================================================================== Departmanlar

public class DepartmentsModule : CrudModuleBase<Department, DepartmentService>
{
    public DepartmentsModule(IServiceProvider services) : base(services) { }

    public override string Caption => "Departmanlar";
    public override string Description => "Departmanlar ve yıllık satın alma bütçeleri.";
    public override string IconKey => Icons.Department;
    protected override string EntityName => "departman";

    protected override void ConfigureColumns(GridView view)
    {
        view.Text(nameof(Department.Code), "Kod", 80);
        view.Text(nameof(Department.Name), "Departman", 250);
        view.Money(nameof(Department.AnnualBudget), "Yıllık Bütçe (₺)", sum: true, width: 150);
    }

    protected override Department CreateNew() => new();

    protected override Task<EntityEditForm<Department>> CreateEditorAsync(Department entity, bool isNew)
        => Task.FromResult<EntityEditForm<Department>>(new DepartmentEditForm(entity, isNew ? "Yeni Departman" : "Departman Düzenle", e => SaveAsync(e, isNew)));

    private sealed class DepartmentEditForm : EntityEditForm<Department>
    {
        public DepartmentEditForm(Department e, string title, Func<Department, Task> save) : base(e, title, save, 460, 200) { }

        protected override void BuildEditors()
        {
            AddText("Kod", nameof(Department.Code), 10);
            AddText("Departman adı", nameof(Department.Name), 100);
            AddNumber("Yıllık bütçe (₺)", nameof(Department.AnnualBudget), increment: 10_000);
        }
    }
}

// ================================================================== Ürünler

public class ProductsModule : CrudModuleBase<Product, ProductService>
{
    private readonly CheckEdit _onlyCritical = new() { Text = "Yalnızca kritik stoktakiler" };

    public ProductsModule(IServiceProvider services) : base(services)
    {
        _onlyCritical.Properties.AutoWidth = true;
        _onlyCritical.CheckedChanged += async (_, _) => await RunAsync(LoadDataAsync);
        AddToolbarSeparator();
        AddToolbarControl(_onlyCritical);
        if (Get<CatalogImportService>().CanImport)
            AddButton("Excel'den Al", Icons.Import, ImportAsync,
                "Ürünleri Excel veya CSV dosyasından toplu ekler ya da günceller (önce önizleme gösterilir).", showOverlay: false);

        // Kritik stoktaki ürünleri kırmızı göster.
        View.RowStyle += (_, e) =>
        {
            if (e.RowHandle >= 0 && View.GetRow(e.RowHandle) is Product { IsBelowMinimumStock: true })
                e.Appearance.ForeColor = StatusColors.Red;
        };
    }

    public override string Caption => "Ürünler";
    public override string Description => "Ürün kataloğu, stok miktarları ve minimum stok seviyeleri.";
    public override string IconKey => Icons.Product;
    protected override string EntityName => "ürün";

    protected override Task<List<Product>> LoadListAsync()
        => _onlyCritical.Checked ? Service.GetCriticalStockAsync() : Service.GetAllAsync();

    protected override void ConfigureColumns(GridView view)
    {
        view.Text(nameof(Product.Code), "Kod", 90);
        view.Text(nameof(Product.Name), "Ürün", 280);
        view.Text("Category.Name", "Kategori", 160);
        view.Text(nameof(Product.Unit), "Birim", 70);
        view.Money(nameof(Product.EstimatedUnitPrice), "Tahmini Fiyat (₺)");
        view.Number(nameof(Product.StockQuantity), "Stok");
        view.Number(nameof(Product.MinimumStockLevel), "Min. Stok");
        view.Bool(nameof(Product.IsBelowMinimumStock), "Kritik");
    }

    protected override Product CreateNew() => new() { Unit = UnitType.Adet };

    private async Task ImportAsync()
    {
        var import = Get<CatalogImportService>();
        using var form = new ImportForm("Ürünleri Excel'den İçe Aktar", "Ürünler", "Kod", CatalogImportService.ProductColumns,
            import.ImportProductsAsync,
            async () => (await Get<CategoryService>().GetAllAsync()).Select(c => c.Name));
        if (form.ShowDialog(FindForm()) != DialogResult.OK || form.Result is not { } result) return;
        await LoadDataAsync();
        Messages.Toast(FindForm(), $"{result.Added} ürün eklendi, {result.Updated} ürün güncellendi.");
    }

    protected override async Task<EntityEditForm<Product>> CreateEditorAsync(Product entity, bool isNew)
    {
        var categories = await Get<CategoryService>().GetAllAsync();
        return new ProductEditForm(entity, isNew ? "Yeni Ürün" : "Ürün Düzenle", e => SaveAsync(e, isNew), categories);
    }

    private sealed class ProductEditForm : EntityEditForm<Product>
    {
        private readonly List<Category> _categories;

        public ProductEditForm(Product e, string title, Func<Product, Task> save, List<Category> categories)
            : base(e, title, save, 520, 400) => _categories = categories;

        protected override void BuildEditors()
        {
            AddText("Ürün kodu", nameof(Product.Code), 30);
            AddText("Ürün adı", nameof(Product.Name), 150);
            AddLookup("Kategori", nameof(Product.CategoryId), _categories, nameof(Category.Id), nameof(Category.Name));
            AddEnum<UnitType>("Birim", nameof(Product.Unit));
            AddNumber("Tahmini birim fiyat (₺)", nameof(Product.EstimatedUnitPrice), increment: 10);
            AddNumber("Stok miktarı", nameof(Product.StockQuantity));
            AddNumber("Minimum stok", nameof(Product.MinimumStockLevel));
            AddMemo("Açıklama", nameof(Product.Description), 500, 60);
        }
    }
}

// ================================================================== Tedarikçiler

public class SuppliersModule : CrudModuleBase<Supplier, SupplierService>
{
    private const string CategoryNamesField = "CategoryNames";

    public SuppliersModule(IServiceProvider services) : base(services)
    {
        View.CustomUnboundColumnData += (_, e) =>
        {
            if (e.IsGetData && e.Column.FieldName == CategoryNamesField && e.Row is Supplier s)
                e.Value = string.Join(", ", s.Categories.Select(c => c.Name).OrderBy(n => n));
        };
        View.RowStyle += (_, e) =>
        {
            if (e.RowHandle >= 0 && View.GetRow(e.RowHandle) is Supplier { IsActive: false })
                e.Appearance.ForeColor = StatusColors.Muted;
        };

        AddToolbarSeparator();
        AddButton("Yapay Zeka Risk Analizi", Icons.Ai, AnalyzeWithAiAsync, showOverlay: false);
        if (Get<CatalogImportService>().CanImport)
            AddButton("Excel'den Al", Icons.Import, ImportAsync,
                "Tedarikçileri Excel veya CSV dosyasından toplu ekler ya da günceller (önce önizleme gösterilir).", showOverlay: false);

        // Kart ve liste görünümü arasında geçiş; seçili kayıt korunur.
        _cards = SupplierCardView.Create(Grid);
        _cards.ItemDoubleClick += async (_, _) => await RunAsync(EditAsync);
        Grid.MainView = _cards;
        _viewToggle = AddButton("Liste Görünümü", Icons.Category, ToggleViewAsync, showOverlay: false);
    }

    private readonly DevExpress.XtraGrid.Views.Tile.TileView _cards;
    private readonly SimpleButton _viewToggle;

    private async Task ImportAsync()
    {
        var import = Get<CatalogImportService>();
        using var form = new ImportForm("Tedarikçileri Excel'den İçe Aktar", "Tedarikçiler", "Vergi No", CatalogImportService.SupplierColumns,
            import.ImportSuppliersAsync,
            async () => (await Get<CategoryService>().GetAllAsync()).Select(c => c.Name));
        if (form.ShowDialog(FindForm()) != DialogResult.OK || form.Result is not { } result) return;
        await LoadDataAsync();
        Messages.Toast(FindForm(), $"{result.Added} tedarikçi eklendi, {result.Updated} tedarikçi güncellendi.");
    }

    private Task ToggleViewAsync()
    {
        var selectedId = ActiveView.Focused<Supplier>()?.Id;
        var toCards = Grid.MainView != _cards;
        Grid.MainView = toCards ? _cards : View;
        _viewToggle.Text = toCards ? "Liste Görünümü" : "Kart Görünümü";
        if (selectedId is { } id) FocusRow(id);
        return Task.CompletedTask;
    }

    private Task AnalyzeWithAiAsync()
    {
        if (ActiveView.Focused<Supplier>() is not { } supplier)
        {
            Messages.Warning(FindForm(), "Önce bir tedarikçi seçin.");
            return Task.CompletedTask;
        }
        return ShowAiResultAsync($"Yapay Zeka Tedarikçi Analizi - {supplier.CompanyName}",
            (ai, ct) => ai.AnalyzeSupplierAsync(supplier.Id, ct));
    }

    public override string Caption => "Tedarikçiler";
    public override string Description => "Tedarikçi kartları, puanları ve tedarik ettikleri kategoriler.";
    public override string IconKey => Icons.Supplier;
    protected override string EntityName => "tedarikçi";

    protected override void ConfigureColumns(GridView view)
    {
        view.Text(nameof(Supplier.CompanyName), "Firma", 240);
        view.Text(nameof(Supplier.TaxNumber), "Vergi No", 100);
        view.Text(nameof(Supplier.ContactName), "Yetkili", 120);
        view.Text(nameof(Supplier.Phone), "Telefon", 110);
        view.Text(nameof(Supplier.Email), "E-posta", 160);
        view.Text(nameof(Supplier.City), "Şehir", 80);

        var categories = view.Columns.AddVisible(CategoryNamesField, "Kategoriler");
        categories.UnboundDataType = typeof(string);
        categories.Width = 200;

        var rating = view.Columns.AddVisible(nameof(Supplier.Rating), "Puan");
        rating.ColumnEdit = new RepositoryItemRatingControl { ItemCount = 5 };
        ((RepositoryItemRatingControl)rating.ColumnEdit).FillPrecision = RatingItemFillPrecision.Half;
        rating.Width = 100;

        view.Bool(nameof(Supplier.IsActive), "Aktif");
    }

    protected override Supplier CreateNew() => new() { IsActive = true, Rating = 3m };

    protected override async Task<EntityEditForm<Supplier>> CreateEditorAsync(Supplier entity, bool isNew)
    {
        var categories = await Get<CategoryService>().GetAllAsync();
        var selected = isNew
            ? new HashSet<int>()
            : (ActiveView.Focused<Supplier>()?.Categories.Select(c => c.Id).ToHashSet() ?? new HashSet<int>());

        SupplierEditForm? form = null;
        form = new SupplierEditForm(entity, isNew ? "Yeni Tedarikçi" : "Tedarikçi Düzenle", async e =>
        {
            await SaveAsync(e, isNew);
            await Service.SetCategoriesAsync(e.Id, form!.SelectedCategoryIds);
        }, categories, selected);
        return form;
    }

    private sealed class SupplierEditForm : EntityEditForm<Supplier>
    {
        private readonly List<Category> _categories;
        private readonly HashSet<int> _selected;
        private readonly CheckedComboBoxEdit _categoryEdit = new();

        public SupplierEditForm(Supplier e, string title, Func<Supplier, Task> save, List<Category> categories, HashSet<int> selected)
            : base(e, title, save, 580, 620)
        {
            _categories = categories;
            _selected = selected;
        }

        public IReadOnlyList<int> SelectedCategoryIds =>
            _categoryEdit.Properties.Items.Cast<CheckedListBoxItem>()
                .Where(i => i.CheckState == CheckState.Checked)
                .Select(i => (int)i.Value)
                .ToList();

        protected override void BuildEditors()
        {
            AddText("Firma adı", nameof(Supplier.CompanyName), 200);
            AddText("Vergi numarası", nameof(Supplier.TaxNumber), 11, "10 veya 11 hane");
            AddText("Yetkili kişi", nameof(Supplier.ContactName), 100);
            AddText("Telefon", nameof(Supplier.Phone), 20);
            AddText("E-posta", nameof(Supplier.Email), 150);
            AddText("Şehir", nameof(Supplier.City), 50);
            AddMemo("Adres", nameof(Supplier.Address), 500, 50);
            AddNumber("Puan (0-5)", nameof(Supplier.Rating), 0, 5, 1, 0.5m);

            foreach (var category in _categories)
                _categoryEdit.Properties.Items.Add(category.Id, category.Name,
                    _selected.Contains(category.Id) ? CheckState.Checked : CheckState.Unchecked, true);
            _categoryEdit.Properties.SeparatorChar = ',';
            AddItem("Kategoriler", _categoryEdit);

            AddCheck("Aktif", nameof(Supplier.IsActive));
        }
    }
}

// ================================================================== Personel

public class EmployeesModule : CrudModuleBase<Employee, EmployeeService>
{
    public EmployeesModule(IServiceProvider services) : base(services)
    {
        if (Service.CanModify)
            AddButton("Parolayı Sıfırla", Icons.Key, ResetPasswordAsync,
                "Parolasını unutan personele tek kullanımlık geçici parola verir; ilk girişte yenisini belirlemesi istenir.", showOverlay: false);
    }

    private async Task ResetPasswordAsync()
    {
        if (ActiveView.Focused<Employee>() is not { } employee) return;
        if (!Messages.Confirm(FindForm(), $"{employee.FullName} için geçici parola oluşturulsun mu?\n\nMevcut parolası hemen geçersiz olur.")) return;

        var temporary = await Service.ResetPasswordAsync(employee.Id);
        Clipboard.SetText(temporary);
        Messages.Info(FindForm(),
            $"Geçici parola: {temporary}\n\nParola panoya kopyalandı; kişiye güvenli bir yoldan iletin. " +
            "Bu pencere kapandıktan sonra parola bir daha gösterilemez. Kullanıcı ilk girişinde kendi parolasını belirleyecek.");
        await LoadDataAsync();
    }

    public override string Caption => "Personel";
    public override string Description => "Kullanıcılar, rolleri ve bağlı oldukları departmanlar.";
    public override string IconKey => Icons.Employee;
    protected override string EntityName => "personel";

    protected override void ConfigureColumns(GridView view)
    {
        view.Text(nameof(Employee.FirstName), "Ad", 110);
        view.Text(nameof(Employee.LastName), "Soyad", 110);
        view.Text(nameof(Employee.Username), "Kullanıcı Adı", 120);
        view.Text("Department.Name", "Departman", 160);
        view.Text(nameof(Employee.Role), "Rol", 150);
        view.Text(nameof(Employee.Email), "E-posta", 200);
        view.Text(nameof(Employee.Phone), "Telefon", 110);
        view.Bool(nameof(Employee.IsActive), "Aktif");
        view.Bool(nameof(Employee.MustChangePassword), "Parola Yenilenecek", 120);
    }

    protected override Employee CreateNew() => new() { IsActive = true, Role = UserRole.Personel };

    protected override async Task<EntityEditForm<Employee>> CreateEditorAsync(Employee entity, bool isNew)
    {
        var departments = await Get<DepartmentService>().GetAllAsync();
        EmployeeEditForm? form = null;
        form = new EmployeeEditForm(entity, isNew ? "Yeni Personel" : "Personel Düzenle", async e =>
        {
            if (isNew) await Service.CreateAsync(e, form!.Password);
            else await Service.UpdateAsync(e);
        }, departments, isNew);
        return form;
    }

    private sealed class EmployeeEditForm : EntityEditForm<Employee>
    {
        private readonly List<Department> _departments;
        private readonly bool _isNew;
        private readonly TextEdit _password = new();

        public EmployeeEditForm(Employee e, string title, Func<Employee, Task> save, List<Department> departments, bool isNew)
            : base(e, title, save, 520, isNew ? 470 : 420)
        {
            _departments = departments;
            _isNew = isNew;
        }

        public string Password => _password.Text;

        protected override void BuildEditors()
        {
            AddText("Ad", nameof(Employee.FirstName), 50);
            AddText("Soyad", nameof(Employee.LastName), 50);
            AddText("Kullanıcı adı", nameof(Employee.Username), 50);
            if (_isNew)
            {
                _password.Properties.UseSystemPasswordChar = true;
                _password.Properties.NullValuePrompt = "En az 8 karakter, harf ve rakam";
                AddItem("Parola", _password);
            }
            AddText("E-posta", nameof(Employee.Email), 150);
            AddText("Telefon", nameof(Employee.Phone), 20);
            AddLookup("Departman", nameof(Employee.DepartmentId), _departments, nameof(Department.Id), nameof(Department.Name));
            AddEnum<UserRole>("Rol", nameof(Employee.Role));
            AddCheck("Aktif", nameof(Employee.IsActive));
        }
    }
}
