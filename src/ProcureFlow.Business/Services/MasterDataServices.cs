using Microsoft.EntityFrameworkCore;
using ProcureFlow.Business.Common;
using ProcureFlow.Business.Security;
using ProcureFlow.Business.Validation;
using ProcureFlow.DataAccess.Repositories;
using ProcureFlow.Entities.Enums;
using ProcureFlow.Entities.Catalog;
using ProcureFlow.Entities.Organization;
using ProcureFlow.Entities.Requests;
using ProcureFlow.Entities.Suppliers;

namespace ProcureFlow.Business.Services;

public class DepartmentService : CrudService<Department>
{
    private readonly IRepository<Employee> _employees;

    public DepartmentService(IRepository<Department> repository, IRepository<Employee> employees, UserSession session)
        : base(repository, new DepartmentValidator())
    {
        _employees = employees;
        _session = session;
    }

    private readonly UserSession _session;
    public override bool CanModify => _session.IsInRole(UserRole.Yonetici);
    protected override void EnsureCanModify(Department d) => _session.RequireRole(UserRole.Yonetici);

    protected override string EntityDisplayName => "Departman";

    public override Task<List<Department>> GetAllAsync()
        => Repository.Query().OrderBy(d => d.Name).ToListAsync();

    protected override async Task BeforeAddAsync(Department d) => await EnsureUniqueCodeAsync(d);
    protected override async Task BeforeUpdateAsync(Department d) => await EnsureUniqueCodeAsync(d);

    protected override async Task BeforeDeleteAsync(Department d)
    {
        if (await _employees.AnyAsync(e => e.DepartmentId == d.Id))
            throw new BusinessRuleException("Personeli bulunan departman silinemez.");
    }

    private async Task EnsureUniqueCodeAsync(Department d)
    {
        if (await Repository.AnyAsync(x => x.Code == d.Code && x.Id != d.Id))
            throw new BusinessRuleException($"'{d.Code}' kodlu bir departman zaten var.");
    }
}

public class CategoryService : CrudService<Category>
{
    private readonly IRepository<Product> _products;

    public CategoryService(IRepository<Category> repository, IRepository<Product> products, UserSession session)
        : base(repository, new CategoryValidator())
    {
        _products = products;
        _session = session;
    }

    private readonly UserSession _session;
    public override bool CanModify => MasterDataRoles.CanEditCatalog(_session);
    protected override void EnsureCanModify(Category c) => MasterDataRoles.RequireCatalogEditor(_session);

    protected override string EntityDisplayName => "Kategori";

    public override Task<List<Category>> GetAllAsync()
        => Repository.Query().OrderBy(c => c.Name).ToListAsync();

    protected override async Task BeforeAddAsync(Category c) => await EnsureUniqueNameAsync(c);
    protected override async Task BeforeUpdateAsync(Category c) => await EnsureUniqueNameAsync(c);

    protected override async Task BeforeDeleteAsync(Category c)
    {
        if (await _products.AnyAsync(p => p.CategoryId == c.Id))
            throw new BusinessRuleException("Bu kategoriye bağlı ürünler var; önce ürünleri taşıyın veya silin.");
    }

    private async Task EnsureUniqueNameAsync(Category c)
    {
        if (await Repository.AnyAsync(x => x.Name == c.Name && x.Id != c.Id))
            throw new BusinessRuleException($"'{c.Name}' adlı bir kategori zaten var.");
    }
}

public class ProductService : CrudService<Product>
{
    private readonly IRepository<PurchaseRequestItem> _requestItems;

    public ProductService(IRepository<Product> repository, IRepository<PurchaseRequestItem> requestItems, UserSession session)
        : base(repository, new ProductValidator())
    {
        _requestItems = requestItems;
        _session = session;
    }

    private readonly UserSession _session;
    public override bool CanModify => MasterDataRoles.CanEditCatalog(_session);
    protected override void EnsureCanModify(Product p) => MasterDataRoles.RequireCatalogEditor(_session);

    protected override string EntityDisplayName => "Ürün";

    public override Task<List<Product>> GetAllAsync()
        => Repository.Query().Include(p => p.Category).OrderBy(p => p.Code).ToListAsync();

    /// <summary>Stoğu minimum seviyenin altına düşmüş ürünler (yeniden sipariş adayları).</summary>
    public Task<List<Product>> GetCriticalStockAsync()
        => Repository.Query().Include(p => p.Category)
            .Where(p => p.StockQuantity < p.MinimumStockLevel)
            .OrderBy(p => p.StockQuantity - p.MinimumStockLevel)
            .ToListAsync();

    protected override async Task BeforeAddAsync(Product p) => await EnsureUniqueCodeAsync(p);
    protected override async Task BeforeUpdateAsync(Product p) => await EnsureUniqueCodeAsync(p);

    protected override async Task BeforeDeleteAsync(Product p)
    {
        if (await _requestItems.AnyAsync(i => i.ProductId == p.Id))
            throw new BusinessRuleException("Satın alma taleplerinde kullanılan ürün silinemez.");
    }

    private async Task EnsureUniqueCodeAsync(Product p)
    {
        if (await Repository.AnyAsync(x => x.Code == p.Code && x.Id != p.Id))
            throw new BusinessRuleException($"'{p.Code}' kodlu bir ürün zaten var.");
    }
}

public class SupplierService : CrudService<Supplier>
{
    private readonly IRepository<Category> _categories;

    public SupplierService(IRepository<Supplier> repository, IRepository<Category> categories, UserSession session)
        : base(repository, new SupplierValidator())
    {
        _categories = categories;
        _session = session;
    }

    private readonly UserSession _session;
    public override bool CanModify => MasterDataRoles.CanEditCatalog(_session);
    protected override void EnsureCanModify(Supplier s) => MasterDataRoles.RequireCatalogEditor(_session);

    protected override string EntityDisplayName => "Tedarikçi";

    public override Task<List<Supplier>> GetAllAsync()
        => Repository.Query().Include(s => s.Categories).OrderBy(s => s.CompanyName).ToListAsync();

    /// <summary>Belirli bir kategoride ürün sağlayan aktif tedarikçiler.</summary>
    public Task<List<Supplier>> GetByCategoryAsync(int categoryId)
        => Repository.Query()
            .Where(s => s.IsActive && s.Categories.Any(c => c.Id == categoryId))
            .OrderByDescending(s => s.Rating)
            .ToListAsync();

    /// <summary>Tedarikçinin hizmet verdiği kategorileri günceller (çoka-çok ilişki).</summary>
    public async Task SetCategoriesAsync(int supplierId, IEnumerable<int> categoryIds)
    {
        MasterDataRoles.RequireCatalogEditor(_session);
        var supplier = await Repository.Table.Include(s => s.Categories).FirstOrDefaultAsync(s => s.Id == supplierId)
                       ?? throw new EntityNotFoundException(EntityDisplayName, supplierId);

        var ids = categoryIds.Distinct().ToList();
        var selected = await _categories.Table.Where(c => ids.Contains(c.Id)).ToListAsync();

        supplier.Categories.Clear();
        foreach (var category in selected)
            supplier.Categories.Add(category);

        await Repository.SaveChangesAsync();
    }

    protected override async Task BeforeAddAsync(Supplier s) => await EnsureUniqueTaxNumberAsync(s);
    protected override async Task BeforeUpdateAsync(Supplier s) => await EnsureUniqueTaxNumberAsync(s);

    private async Task EnsureUniqueTaxNumberAsync(Supplier s)
    {
        if (await Repository.AnyAsync(x => x.TaxNumber == s.TaxNumber && x.Id != s.Id))
            throw new BusinessRuleException($"'{s.TaxNumber}' vergi numaralı bir tedarikçi zaten kayıtlı.");
    }
}

public class EmployeeService : CrudService<Employee>
{
    public const int MinPasswordLength = 8;

    private readonly IPasswordHasher _hasher;

    public EmployeeService(IRepository<Employee> repository, IPasswordHasher hasher, UserSession session)
        : base(repository, new EmployeeValidator())
    {
        _hasher = hasher;
        _session = session;
    }

    private readonly UserSession _session;
    public override bool CanModify => _session.IsInRole(UserRole.Yonetici);
    protected override void EnsureCanModify(Employee e) => _session.RequireRole(UserRole.Yonetici);

    protected override string EntityDisplayName => "Personel";

    public override Task<List<Employee>> GetAllAsync()
        => Repository.Query().Include(e => e.Department).OrderBy(e => e.FirstName).ThenBy(e => e.LastName).ToListAsync();

    /// <summary>Yeni personeli parolasını özetleyerek kaydeder.</summary>
    public async Task<Employee> CreateAsync(Employee employee, string password)
    {
        EnsurePasswordPolicy(password);
        employee.PasswordHash = _hasher.Hash(password);
        return await AddAsync(employee);
    }

    public async Task ChangePasswordAsync(int employeeId, string currentPassword, string newPassword)
    {
        if (_session.RequireUser().Id != employeeId)
            throw new BusinessRuleException("Yalnızca kendi parolanızı değiştirebilirsiniz.");
        var employee = await GetByIdAsync(employeeId);
        if (!_hasher.Verify(currentPassword, employee.PasswordHash))
            throw new BusinessRuleException("Mevcut parola hatalı.");

        EnsurePasswordPolicy(newPassword);
        employee.PasswordHash = _hasher.Hash(newPassword);
        employee.MustChangePassword = false;
        await Repository.SaveChangesAsync();
    }

    /// <summary>
    /// Yönetici, parolasını unutan personele geçici parola verir. Kullanıcı ilk girişte yeni parola belirlemek
    /// zorundadır. Geçici parola yalnızca bir kez (bu dönüş değeriyle) gösterilir, hiçbir yerde saklanmaz.
    /// </summary>
    public async Task<string> ResetPasswordAsync(int employeeId)
    {
        _session.RequireRole(UserRole.Yonetici);
        var employee = await GetByIdAsync(employeeId);
        var temporary = GenerateTemporaryPassword();
        employee.PasswordHash = _hasher.Hash(temporary);
        employee.MustChangePassword = true;
        await Repository.SaveChangesAsync();
        return temporary;
    }

    /// <summary>Karışabilecek karakterler (0/O, 1/l/I) olmadan, harf ve rakam içeren 10 karakter.</summary>
    public static string GenerateTemporaryPassword()
    {
        const string letters = "abcdefghjkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ", digits = "23456789";
        var chars = new char[10];
        for (var i = 0; i < chars.Length; i++)
        {
            var pool = i is 3 or 7 ? digits : letters;
            chars[i] = pool[System.Security.Cryptography.RandomNumberGenerator.GetInt32(pool.Length)];
        }
        return new string(chars);
    }

    protected override async Task BeforeAddAsync(Employee e)
    {
        if (string.IsNullOrEmpty(e.PasswordHash))
            throw new BusinessRuleException("Personel parola belirlenmeden eklenemez.");
        await EnsureUniqueUsernameAsync(e);
    }

    protected override Task BeforeUpdateAsync(Employee e) => EnsureUniqueUsernameAsync(e);

    private async Task EnsureUniqueUsernameAsync(Employee e)
    {
        if (await Repository.AnyAsync(x => x.Username == e.Username && x.Id != e.Id))
            throw new BusinessRuleException($"'{e.Username}' kullanıcı adı zaten kullanılıyor.");
    }

    private static void EnsurePasswordPolicy(string password)
    {
        if (string.IsNullOrEmpty(password) || password.Length < MinPasswordLength
            || !password.Any(char.IsDigit) || !password.Any(char.IsLetter))
            throw new BusinessRuleException($"Parola en az {MinPasswordLength} karakter olmalı, harf ve rakam içermelidir.");
    }
}

/// <summary>Ürün, kategori ve tedarikçi tanımlarını yalnızca satın alma uzmanı ve yönetici değiştirebilir.</summary>
internal static class MasterDataRoles
{
    public static bool CanEditCatalog(UserSession session) => session.IsInRole(UserRole.SatinAlmaUzmani, UserRole.Yonetici);

    public static void RequireCatalogEditor(UserSession session)
    {
        if (!CanEditCatalog(session))
            throw new BusinessRuleException("Ürün, kategori ve tedarikçi tanımlarını yalnızca satın alma uzmanı veya yönetici değiştirebilir.");
    }
}
