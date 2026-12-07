using Microsoft.EntityFrameworkCore;
using ProcureFlow.Business.Common;
using ProcureFlow.DataAccess.Context;
using ProcureFlow.Entities.Enums;

namespace ProcureFlow.Business.Services;

public sealed record DashboardSummary(
    int PendingApprovals,
    int OpenOrders,
    decimal MonthSpend,
    decimal YearSpend,
    int OverdueInvoiceCount,
    decimal OverdueAmount,
    int CriticalStockCount,
    int ActiveSupplierCount);

public sealed record MonthlySpend(DateTime Month, decimal Amount)
{
    public string Label => Month.ToString("MMM yyyy", new System.Globalization.CultureInfo("tr-TR"));
}

public sealed record CategorySpend(string Category, decimal Amount);
public sealed record SupplierSpend(string Supplier, decimal Amount, int InvoiceCount);
public sealed record DepartmentBudgetUsage(string Department, decimal Budget, decimal Committed)
{
    public decimal UsagePercent => Budget == 0 ? 0 : Math.Round(Committed / Budget * 100m, 1);
}

/// <summary>Ana ekran göstergeleri ve grafikleri için özet veriler üretir.</summary>
public class DashboardService
{
    private readonly ProcureFlowDbContext _db;
    private readonly IDateTimeProvider _clock;

    public DashboardService(ProcureFlowDbContext db, IDateTimeProvider clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<DashboardSummary> GetSummaryAsync()
    {
        var today = _clock.Today;
        var monthStart = new DateTime(today.Year, today.Month, 1);
        var yearStart = new DateTime(today.Year, 1, 1);

        var pending = await _db.PurchaseRequests.CountAsync(r => r.Status == RequestStatus.OnayBekliyor);
        var openOrders = await _db.PurchaseOrders.CountAsync(o =>
            o.Status == OrderStatus.Olusturuldu || o.Status == OrderStatus.TedarikciyeGonderildi || o.Status == OrderStatus.KismenTeslimAlindi);
        var critical = await _db.Products.CountAsync(p => p.StockQuantity < p.MinimumStockLevel);
        var suppliers = await _db.Suppliers.CountAsync(s => s.IsActive);

        // Tutarlar hesaplanan özellikler olduğu için faturalar kalemleriyle birlikte belleğe alınır.
        var invoices = await _db.Invoices.AsNoTracking().Include(i => i.Items)
            .Where(i => i.Status != InvoiceStatus.Iptal && i.DocumentDate >= yearStart.AddYears(-1))
            .ToListAsync();

        var overdue = invoices.Where(i => i.IsOverdue(today)).ToList();

        return new DashboardSummary(
            pending,
            openOrders,
            invoices.Where(i => i.DocumentDate >= monthStart).Sum(i => i.GrandTotal),
            invoices.Where(i => i.DocumentDate >= yearStart).Sum(i => i.GrandTotal),
            overdue.Count,
            overdue.Sum(i => i.RemainingAmount),
            critical,
            suppliers);
    }

    /// <summary>Son <paramref name="months"/> ayın aylık harcamaları (boş aylar sıfır olarak döner).</summary>
    public async Task<List<MonthlySpend>> GetMonthlySpendAsync(int months = 12)
    {
        var today = _clock.Today;
        var firstMonth = new DateTime(today.Year, today.Month, 1).AddMonths(-(months - 1));

        var invoices = await _db.Invoices.AsNoTracking().Include(i => i.Items)
            .Where(i => i.Status != InvoiceStatus.Iptal && i.DocumentDate >= firstMonth)
            .ToListAsync();

        return Enumerable.Range(0, months)
            .Select(offset => firstMonth.AddMonths(offset))
            .Select(month => new MonthlySpend(month, invoices
                .Where(i => i.DocumentDate.Year == month.Year && i.DocumentDate.Month == month.Month)
                .Sum(i => i.GrandTotal)))
            .ToList();
    }

    public async Task<List<CategorySpend>> GetSpendByCategoryAsync()
    {
        var items = await _db.InvoiceItems.AsNoTracking()
            .Include(i => i.Product).ThenInclude(p => p.Category)
            .Where(i => i.Invoice.Status != InvoiceStatus.Iptal)
            .ToListAsync();

        return items.GroupBy(i => i.Product.Category.Name)
            .Select(g => new CategorySpend(g.Key, g.Sum(i => i.LineTotal)))
            .OrderByDescending(x => x.Amount)
            .ToList();
    }

    public async Task<List<SupplierSpend>> GetTopSuppliersAsync(int top = 5)
    {
        var invoices = await _db.Invoices.AsNoTracking()
            .Include(i => i.Supplier).Include(i => i.Items)
            .Where(i => i.Status != InvoiceStatus.Iptal)
            .ToListAsync();

        return invoices.GroupBy(i => i.Supplier.CompanyName)
            .Select(g => new SupplierSpend(g.Key, g.Sum(i => i.GrandTotal), g.Count()))
            .OrderByDescending(x => x.Amount)
            .Take(top)
            .ToList();
    }

    public async Task<List<DepartmentBudgetUsage>> GetDepartmentBudgetsAsync()
    {
        var year = _clock.Today.Year;
        var departments = await _db.Departments.AsNoTracking().ToListAsync();
        var requests = await _db.PurchaseRequests.AsNoTracking()
            .Include(r => r.Items).ThenInclude(i => i.Product)
            .Where(r => r.RequestDate.Year == year && BudgetService.CommittedStatuses.Contains(r.Status))
            .ToListAsync();

        return departments
            .Select(d => new DepartmentBudgetUsage(d.Name, d.AnnualBudget,
                requests.Where(r => r.DepartmentId == d.Id).Sum(r => r.EstimatedTotal)))
            .OrderByDescending(x => x.UsagePercent)
            .ToList();
    }
}
