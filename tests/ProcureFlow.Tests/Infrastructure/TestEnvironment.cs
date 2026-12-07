using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ProcureFlow.Business.Common;
using ProcureFlow.Business.DependencyInjection;
using ProcureFlow.Business.Security;
using ProcureFlow.DataAccess.Context;
using ProcureFlow.Entities.Catalog;
using ProcureFlow.Entities.Enums;
using ProcureFlow.Entities.Organization;
using ProcureFlow.Entities.Suppliers;

namespace ProcureFlow.Tests.Infrastructure;

/// <summary>Her test için bellek içi veritabanı ve küçük bir başlangıç veri seti hazırlar.</summary>
public sealed class TestEnvironment : IAsyncDisposable
{
    private readonly ServiceProvider _root;
    private readonly IServiceScope _scope;

    public FixedClock Clock { get; } = new(new DateTime(2026, 12, 7, 10, 0, 0));
    public IServiceProvider Services => _scope.ServiceProvider;
    public ProcureFlowDbContext Db => Services.GetRequiredService<ProcureFlowDbContext>();
    public UserSession Session => Services.GetRequiredService<UserSession>();

    public Department It { get; private set; } = null!;
    public Department Hr { get; private set; } = null!;
    public Employee Admin { get; private set; } = null!;
    public Employee Buyer { get; private set; } = null!;
    public Employee ItManager { get; private set; } = null!;
    public Employee HrManager { get; private set; } = null!;
    public Employee ItStaff { get; private set; } = null!;
    public Product Laptop { get; private set; } = null!;
    public Product Mouse { get; private set; } = null!;
    public Supplier SupplierA { get; private set; } = null!;
    public Supplier SupplierB { get; private set; } = null!;

    private TestEnvironment(Action<IServiceCollection>? configure)
    {
        var dbName = Guid.NewGuid().ToString();
        var services = new ServiceCollection();
        services.AddDbContext<ProcureFlowDbContext>((sp, o) => o.UseInMemoryDatabase(dbName)
            .AddInterceptors(sp.GetRequiredService<ProcureFlow.DataAccess.Auditing.AuditSaveChangesInterceptor>()));
        services.AddProcureFlowCore();
        services.AddSingleton<IDateTimeProvider>(Clock);
        configure?.Invoke(services);

        _root = services.BuildServiceProvider();
        _scope = _root.CreateScope();
    }

    /// <param name="configure">Servisleri değiştirmek için (ör. sahte yapay zeka sağlayıcısı).</param>
    public static async Task<TestEnvironment> CreateAsync(Action<IServiceCollection>? configure = null)
    {
        var env = new TestEnvironment(configure);
        await env.SeedAsync();
        return env;
    }

    public T Get<T>() where T : notnull => Services.GetRequiredService<T>();

    public void SignIn(Employee employee) => Session.SignIn(employee);

    private async Task SeedAsync()
    {
        using var _ = ProcureFlow.DataAccess.Auditing.AuditScope.Suppress();
        var hasher = Get<IPasswordHasher>();

        It = new Department { Code = "BT", Name = "Bilgi Teknolojileri", AnnualBudget = 100_000m };
        Hr = new Department { Code = "IK", Name = "İnsan Kaynakları", AnnualBudget = 50_000m };

        Employee E(string user, UserRole role, Department d) => new()
        {
            FirstName = user, LastName = "Test", Username = user, Email = $"{user}@test.com",
            PasswordHash = hasher.Hash("Parola123"), Role = role, Department = d
        };

        Admin = E("admin", UserRole.Yonetici, It);
        Buyer = E("buyer", UserRole.SatinAlmaUzmani, It);
        ItManager = E("itmanager", UserRole.DepartmanYoneticisi, It);
        HrManager = E("hrmanager", UserRole.DepartmanYoneticisi, Hr);
        ItStaff = E("itstaff", UserRole.Personel, It);

        var category = new Category { Name = "Donanım" };
        Laptop = new Product { Code = "LPT", Name = "Laptop", Category = category, EstimatedUnitPrice = 30_000m, StockQuantity = 1, MinimumStockLevel = 2 };
        Mouse = new Product { Code = "MS", Name = "Mouse", Category = category, EstimatedUnitPrice = 500m, StockQuantity = 10, MinimumStockLevel = 5 };

        SupplierA = new Supplier { CompanyName = "Alfa", TaxNumber = "1111111111", Rating = 4.5m, Categories = { category } };
        SupplierB = new Supplier { CompanyName = "Beta", TaxNumber = "2222222222", Rating = 3.0m, Categories = { category } };

        Db.AddRange(It, Hr, Admin, Buyer, ItManager, HrManager, ItStaff, category, Laptop, Mouse, SupplierA, SupplierB);
        await Db.SaveChangesAsync();
    }

    public async ValueTask DisposeAsync()
    {
        _scope.Dispose();
        await _root.DisposeAsync();
    }
}
