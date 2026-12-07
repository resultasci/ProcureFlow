using Microsoft.EntityFrameworkCore;
using ProcureFlow.Business.Approvals;
using ProcureFlow.Business.Common;
using ProcureFlow.Business.Services;
using ProcureFlow.DataAccess.Context;
using ProcureFlow.Entities.Enums;
using ProcureFlow.Entities.Organization;

namespace ProcureFlow.Business.Notifications;

/// <summary>Kaynakların ortak atası: veritabanı, saat ve satın alma rolü kontrolü.</summary>
public abstract class NotificationSourceBase : INotificationSource
{
    protected NotificationSourceBase(ProcureFlowDbContext db, IDateTimeProvider clock)
    {
        Db = db;
        Clock = clock;
    }

    protected ProcureFlowDbContext Db { get; }
    protected IDateTimeProvider Clock { get; }
    protected DateTime Today => Clock.Today;

    protected static bool IsBuyer(Employee user) => user.Role is UserRole.SatinAlmaUzmani or UserRole.Yonetici;

    public abstract bool AppliesTo(Employee user);

    public abstract Task<IReadOnlyList<Notification>> GetAsync(Employee user, CancellationToken cancellationToken = default);
}

/// <summary>
/// Onay bekleyen talepler, yalnızca zincirde sıradaki seviyede imza yetkisi olan kullanıcıya bildirilir
/// (departman yöneticisine kendi departmanı, limit aşan taleplerde genel müdüre).
/// </summary>
public sealed class PendingApprovalSource : NotificationSourceBase
{
    private readonly ApprovalChain _chain;

    public PendingApprovalSource(ProcureFlowDbContext db, IDateTimeProvider clock, ApprovalChain chain) : base(db, clock) => _chain = chain;

    public override bool AppliesTo(Employee user) => user.CanApproveRequests;

    public override async Task<IReadOnlyList<Notification>> GetAsync(Employee user, CancellationToken cancellationToken = default)
    {
        var query = Db.PurchaseRequests.AsNoTracking().Include(r => r.Requester).Include(r => r.Approvals)
            .Include(r => r.Items).ThenInclude(i => i.Product)
            .Where(r => r.Status == RequestStatus.OnayBekliyor);
        if (user.Role == UserRole.DepartmanYoneticisi)
            query = query.Where(r => r.DepartmentId == user.DepartmentId);

        var requests = await query.ToListAsync(cancellationToken);
        return requests
            .Select(r => (Request: r, Level: _chain.PendingLevel(r)))
            .Where(x => x.Level is not null && x.Level.CanApprove(user, x.Request, out _))
            .Select(x =>
            {
                var r = x.Request;
                var urgent = r.NeededByDate is { } needed && (needed.Date - Today).Days <= 3;
                var level = x.Level!.Level > 1 ? $" ({x.Level.Name} onayı)" : string.Empty;
                return new Notification(
                    $"{r.RequestNo} onayınızı bekliyor{level}",
                    $"{r.Title} · {r.Requester?.FullName} · {r.EstimatedTotal:N0} ₺" + (urgent ? $" · ihtiyaç tarihi {r.NeededByDate:dd.MM}" : string.Empty),
                    urgent ? NotificationSeverity.Critical : NotificationSeverity.Warning,
                    NotificationTarget.PurchaseRequests, r.Id, r.RequestDate);
            }).ToList();
    }
}

/// <summary>Vadesi geçmiş ya da bir hafta içinde dolacak ödenmemiş faturalar.</summary>
public sealed class InvoiceDueSource : NotificationSourceBase
{
    public const int WarningDays = 7;

    public InvoiceDueSource(ProcureFlowDbContext db, IDateTimeProvider clock) : base(db, clock) { }

    public override bool AppliesTo(Employee user) => IsBuyer(user);

    public override async Task<IReadOnlyList<Notification>> GetAsync(Employee user, CancellationToken cancellationToken = default)
    {
        var limit = Today.AddDays(WarningDays);
        var invoices = await Db.Invoices.AsNoTracking().Include(i => i.Supplier).Include(i => i.Items)
            .Where(i => (i.Status == InvoiceStatus.Odenmedi || i.Status == InvoiceStatus.KismenOdendi) && i.DueDate <= limit)
            .ToListAsync(cancellationToken);

        return invoices.Select(i =>
        {
            var days = (i.DueDate.Date - Today).Days;
            var overdue = days < 0;
            return new Notification(
                overdue ? $"{i.DocumentNo} vadesi {-days} gün geçti" : days == 0 ? $"{i.DocumentNo} vadesi bugün" : $"{i.DocumentNo} vadesine {days} gün kaldı",
                $"{i.Supplier?.CompanyName} · kalan {i.RemainingAmount:N2} ₺",
                overdue ? NotificationSeverity.Critical : NotificationSeverity.Warning,
                NotificationTarget.Invoices, i.Id, i.DueDate);
        }).ToList();
    }
}

/// <summary>Minimum stok seviyesinin altına düşen ürünler (tek özet bildirim).</summary>
public sealed class CriticalStockSource : NotificationSourceBase
{
    public CriticalStockSource(ProcureFlowDbContext db, IDateTimeProvider clock) : base(db, clock) { }

    public override bool AppliesTo(Employee user) => IsBuyer(user);

    public override async Task<IReadOnlyList<Notification>> GetAsync(Employee user, CancellationToken cancellationToken = default)
    {
        var names = await Db.Products.AsNoTracking()
            .Where(p => p.StockQuantity < p.MinimumStockLevel)
            .OrderBy(p => p.Name).Select(p => p.Name).ToListAsync(cancellationToken);
        if (names.Count == 0) return Array.Empty<Notification>();

        var preview = string.Join(", ", names.Take(3)) + (names.Count > 3 ? $" ve {names.Count - 3} ürün daha" : string.Empty);
        return new[]
        {
            new Notification($"{names.Count} ürün kritik stokta", preview, NotificationSeverity.Warning, NotificationTarget.Products, null, Today)
        };
    }
}

/// <summary>Beklenen teslim tarihi geçmiş, hâlâ teslim alınmamış siparişler.</summary>
public sealed class LateDeliverySource : NotificationSourceBase
{
    public LateDeliverySource(ProcureFlowDbContext db, IDateTimeProvider clock) : base(db, clock) { }

    public override bool AppliesTo(Employee user) => IsBuyer(user);

    public override async Task<IReadOnlyList<Notification>> GetAsync(Employee user, CancellationToken cancellationToken = default)
    {
        var orders = await Db.PurchaseOrders.AsNoTracking().Include(o => o.Supplier)
            .Where(o => (o.Status == OrderStatus.TedarikciyeGonderildi || o.Status == OrderStatus.KismenTeslimAlindi)
                        && o.ExpectedDeliveryDate != null && o.ExpectedDeliveryDate < Today)
            .ToListAsync(cancellationToken);

        return orders.Select(o => new Notification(
            $"{o.DocumentNo} teslimatı gecikti",
            $"{o.Supplier?.CompanyName} · beklenen {o.ExpectedDeliveryDate:dd.MM.yyyy} ({(Today - o.ExpectedDeliveryDate!.Value.Date).Days} gün)",
            NotificationSeverity.Critical, NotificationTarget.PurchaseOrders, o.Id, o.ExpectedDeliveryDate)).ToList();
    }
}

/// <summary>Geçerlilik süresi üç gün içinde dolacak, henüz karara bağlanmamış teklifler.</summary>
public sealed class ExpiringQuotationSource : NotificationSourceBase
{
    public const int WarningDays = 3;

    public ExpiringQuotationSource(ProcureFlowDbContext db, IDateTimeProvider clock) : base(db, clock) { }

    public override bool AppliesTo(Employee user) => IsBuyer(user);

    public override async Task<IReadOnlyList<Notification>> GetAsync(Employee user, CancellationToken cancellationToken = default)
    {
        var limit = Today.AddDays(WarningDays);
        var quotations = await Db.Quotations.AsNoTracking().Include(q => q.Supplier).Include(q => q.PurchaseRequest)
            .Where(q => q.Status == QuotationStatus.Beklemede && q.ValidUntil >= Today && q.ValidUntil <= limit)
            .ToListAsync(cancellationToken);

        return quotations.Select(q => new Notification(
            $"{q.DocumentNo} geçerliliği {(q.ValidUntil.Date - Today).Days} gün içinde doluyor",
            $"{q.Supplier?.CompanyName} · talep {q.PurchaseRequest?.RequestNo}",
            NotificationSeverity.Info, NotificationTarget.Quotations, q.PurchaseRequestId, q.ValidUntil)).ToList();
    }
}

/// <summary>Kullanıcının kendi taleplerinde son iki haftada verilen kararlar (onay / ret).</summary>
public sealed class MyRequestDecisionSource : NotificationSourceBase
{
    public const int LookbackDays = 14;

    public MyRequestDecisionSource(ProcureFlowDbContext db, IDateTimeProvider clock) : base(db, clock) { }

    public override bool AppliesTo(Employee user) => true;

    public override async Task<IReadOnlyList<Notification>> GetAsync(Employee user, CancellationToken cancellationToken = default)
    {
        var since = Today.AddDays(-LookbackDays);
        var requests = await Db.PurchaseRequests.AsNoTracking().Include(r => r.ApprovedBy)
            .Where(r => r.RequesterId == user.Id && r.ApprovedAt != null && r.ApprovedAt >= since
                        && (r.Status == RequestStatus.Onaylandi || r.Status == RequestStatus.Reddedildi))
            .ToListAsync(cancellationToken);

        return requests.Select(r => r.Status == RequestStatus.Reddedildi
            ? new Notification($"{r.RequestNo} reddedildi", $"{r.ApprovedBy?.FullName}: {r.RejectionReason}",
                NotificationSeverity.Warning, NotificationTarget.PurchaseRequests, r.Id, r.ApprovedAt)
            : new Notification($"{r.RequestNo} onaylandı", $"{r.Title} · {r.ApprovedBy?.FullName}",
                NotificationSeverity.Info, NotificationTarget.PurchaseRequests, r.Id, r.ApprovedAt)).ToList();
    }
}

/// <summary>
/// Bütçe kullanımı uyarı eşiğini (%80) geçen ya da bekleyen taleplerle aşılacak departmanlar.
/// Yönetici tüm departmanları, departman yöneticisi kendi departmanını görür.
/// </summary>
public sealed class BudgetThresholdSource : NotificationSourceBase
{
    private readonly BudgetService _budgets;

    public BudgetThresholdSource(ProcureFlowDbContext db, IDateTimeProvider clock, BudgetService budgets) : base(db, clock) => _budgets = budgets;

    public override bool AppliesTo(Employee user) => user.Role is UserRole.Yonetici or UserRole.DepartmanYoneticisi;

    public override async Task<IReadOnlyList<Notification>> GetAsync(Employee user, CancellationToken cancellationToken = default)
    {
        var report = await _budgets.GetReportAsync(Today.Year);
        return report
            .Where(r => r.Level != BudgetLevel.Normal)
            .Select(r => r.Level == BudgetLevel.Exceeded
                ? new Notification($"{r.Department} bütçesi aşıldı",
                    $"Kullanım %{r.UsagePercent:N0} · aşım {(-r.Remaining):N0} ₺", NotificationSeverity.Critical,
                    NotificationTarget.Budgets, r.DepartmentId, null)
                : new Notification($"{r.Department} bütçesinin %{r.UsagePercent:N0}'i kullanıldı",
                    r.ProjectedPercent >= 100
                        ? $"Bekleyen talepler onaylanırsa %{r.ProjectedPercent:N0} olacak · kalan {r.Remaining:N0} ₺"
                        : $"Kalan {r.Remaining:N0} ₺ · yıl sonu tahmini %{r.ForecastPercent:N0}",
                    NotificationSeverity.Warning, NotificationTarget.Budgets, r.DepartmentId, null))
            .ToList();
    }
}

/// <summary>Son 12 ayda performans notu D'ye (puan &lt; 2,5) düşen tedarikçiler; satın alma birimine.</summary>
public sealed class LowSupplierPerformanceSource : NotificationSourceBase
{
    private readonly SupplierPerformanceService _performance;

    public LowSupplierPerformanceSource(ProcureFlowDbContext db, IDateTimeProvider clock, SupplierPerformanceService performance)
        : base(db, clock) => _performance = performance;

    public override bool AppliesTo(Employee user) => IsBuyer(user);

    public override async Task<IReadOnlyList<Notification>> GetAsync(Employee user, CancellationToken cancellationToken = default)
    {
        var scores = await _performance.GetScorecardAsync(Today.AddMonths(-12));
        return scores
            .Where(s => s.Score is < 2.5m)
            .Select(s => new Notification(
                $"{s.Supplier} performansı düşük (not {s.Grade})",
                $"Zamanında teslim %{s.OnTimeRate:N0} · iptal %{s.CancelRate:N0} · hesaplanan puan {s.Score:N1}",
                NotificationSeverity.Warning, NotificationTarget.Suppliers, s.SupplierId, null))
            .ToList();
    }
}
