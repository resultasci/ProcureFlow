using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ProcureFlow.Business.Common;
using ProcureFlow.Business.Numbering;
using ProcureFlow.Business.Security;
using ProcureFlow.Business.Seed;
using ProcureFlow.Business.Services;
using ProcureFlow.DataAccess.Context;
using ProcureFlow.DataAccess.Repositories;

namespace ProcureFlow.Business.DependencyInjection;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Veri erişim ve iş katmanı servislerini kaydeder. Masaüstü uygulamasında her form kendi
    /// kapsamını (scope) açar; böylece her ekran kendi DbContext örneğiyle çalışır.
    /// </summary>
    public static IServiceCollection AddProcureFlow(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<ProcureFlowDbContext>(o => o.UseSqlServer(connectionString), ServiceLifetime.Scoped);
        return services.AddProcureFlowCore();
    }

    /// <summary>DbContext dışındaki tüm servisler (testlerde farklı sağlayıcı ile kullanılabilir).</summary>
    public static IServiceCollection AddProcureFlowCore(this IServiceCollection services)
    {
        services.AddScoped(typeof(IRepository<>), typeof(Repository<>));

        services.AddSingleton<IDateTimeProvider, SystemDateTimeProvider>();
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddSingleton<UserSession>();

        services.AddScoped<IDocumentNumberGenerator, DocumentNumberGenerator>();
        services.AddScoped<AuthService>();
        services.AddScoped<DepartmentService>();
        services.AddScoped<EmployeeService>();
        services.AddScoped<CategoryService>();
        services.AddScoped<ProductService>();
        services.AddScoped<SupplierService>();
        services.AddScoped<BudgetService>();
        services.AddScoped<PurchaseRequestService>();
        services.AddScoped<QuotationService>();
        services.AddScoped<PurchaseOrderService>();
        services.AddScoped<InvoiceService>();
        services.AddScoped<DashboardService>();

        services.AddScoped<DemoDataSeeder>();
        services.AddScoped<DatabaseInitializer>();
        return services;
    }
}
