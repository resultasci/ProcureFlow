using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ProcureFlow.Business.Ai;
using ProcureFlow.Business.Approvals;
using ProcureFlow.Business.Auditing;
using ProcureFlow.DataAccess.Auditing;
using ProcureFlow.Business.Common;
using ProcureFlow.Business.Notifications;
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
    public static IServiceCollection AddProcureFlow(this IServiceCollection services, string connectionString, AiOptions? aiOptions = null, Email.EmailOptions? emailOptions = null)
    {
        services.AddDbContext<ProcureFlowDbContext>(
            (sp, o) => o.UseSqlServer(connectionString).AddInterceptors(sp.GetRequiredService<AuditSaveChangesInterceptor>()),
            ServiceLifetime.Scoped);
        return services.AddProcureFlowCore(aiOptions, emailOptions);
    }

    /// <summary>DbContext dışındaki tüm servisler (testlerde farklı sağlayıcı ile kullanılabilir).</summary>
    public static IServiceCollection AddProcureFlowCore(this IServiceCollection services, AiOptions? aiOptions = null, Email.EmailOptions? emailOptions = null)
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

        // Çok seviyeli onay: eşikler ApprovalPolicy içinde, zincir uygulama boyunca tek örnek.
        services.AddSingleton(new ApprovalPolicy());
        services.AddSingleton<ApprovalChain>();
        services.AddScoped<PurchaseRequestService>();
        services.AddScoped<QuotationService>();
        services.AddScoped<PurchaseOrderService>();
        services.AddScoped<InvoiceService>();
        services.AddScoped<DashboardService>();
        services.AddScoped<SupplierPerformanceService>();
        services.AddScoped<AttachmentService>();
        services.AddScoped<BackupService>();
        services.AddScoped<ProcureFlow.Business.Import.CatalogImportService>();

        // Hareket geçmişi: her SaveChanges, EF Core ara katmanı tarafından AuditLogs tablosuna işlenir.
        services.AddScoped<IAuditContext, SessionAuditContext>();
        services.AddScoped<AuditSaveChangesInterceptor>();
        services.AddScoped<AuditService>();

        // Bildirim kaynakları: her uyarı türü ayrı bir sınıftır, NotificationService hepsini birlikte çalıştırır.
        services.AddScoped<INotificationSource, PendingApprovalSource>();
        services.AddScoped<INotificationSource, InvoiceDueSource>();
        services.AddScoped<INotificationSource, CriticalStockSource>();
        services.AddScoped<INotificationSource, LateDeliverySource>();
        services.AddScoped<INotificationSource, ExpiringQuotationSource>();
        services.AddScoped<INotificationSource, MyRequestDecisionSource>();
        services.AddScoped<INotificationSource, BudgetThresholdSource>();
        services.AddScoped<INotificationSource, LowSupplierPerformanceSource>();
        services.AddScoped<NotificationService>();

        // Yapay zeka: tek HttpClient örneği uygulama boyunca paylaşılır (soket tükenmesini önler).
        var ai = aiOptions ?? new AiOptions();
        services.AddSingleton(ai);
        services.AddSingleton<IAiTextGenerator>(_ => new GeminiTextGenerator(new HttpClient(), ai));
        services.AddScoped<AiAssistantService>();
        services.AddScoped<AiQuestionService>();

        // E-posta: ayarlanmamışsa gönderici sessizce devre dışıdır.
        var email = emailOptions ?? new Email.EmailOptions();
        services.AddSingleton(email);
        services.TryAddSingleton<Email.IEmailSender>(_ => new Email.SmtpEmailSender(email));
        services.AddScoped<Email.WorkflowMailer>();

        services.AddScoped<DemoDataSeeder>();
        services.AddScoped<DatabaseInitializer>();
        return services;
    }
}
