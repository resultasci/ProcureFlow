using Microsoft.EntityFrameworkCore;
using ProcureFlow.Business.Common;
using ProcureFlow.DataAccess.Repositories;
using ProcureFlow.Entities.Enums;
using ProcureFlow.Entities.Organization;
using ProcureFlow.Entities.Requests;

namespace ProcureFlow.Business.Services;

/// <summary>Bir departmanın yıllık bütçe kullanım özeti.</summary>
public sealed record BudgetStatus(decimal AnnualBudget, decimal Committed)
{
    public decimal Remaining => AnnualBudget - Committed;
    public decimal UsagePercent => AnnualBudget == 0 ? 0 : Math.Round(Committed / AnnualBudget * 100m, 1);
    public bool CanAfford(decimal amount) => amount <= Remaining;
}

public class BudgetService
{
    /// <summary>Bütçeden pay ayrılmış sayılan talep durumları.</summary>
    public static readonly RequestStatus[] CommittedStatuses =
    {
        RequestStatus.Onaylandi, RequestStatus.TeklifAsamasinda, RequestStatus.SiparisVerildi, RequestStatus.Tamamlandi
    };

    private readonly IRepository<Department> _departments;
    private readonly IRepository<PurchaseRequest> _requests;
    private readonly IDateTimeProvider _clock;

    private readonly UserSession _session;

    public BudgetService(IRepository<Department> departments, IRepository<PurchaseRequest> requests, IDateTimeProvider clock, UserSession session)
    {
        _departments = departments;
        _requests = requests;
        _clock = clock;
        _session = session;
    }

    public async Task<BudgetStatus> GetStatusAsync(int departmentId, int? year = null)
    {
        var targetYear = year ?? _clock.Today.Year;
        var department = await _departments.GetByIdAsync(departmentId)
                         ?? throw new EntityNotFoundException("Departman", departmentId);

        var requests = await _requests.Query()
            .Include(r => r.Items).ThenInclude(i => i.Product)
            .Where(r => r.DepartmentId == departmentId
                        && r.RequestDate.Year == targetYear
                        && CommittedStatuses.Contains(r.Status))
            .ToListAsync();

        return new BudgetStatus(department.AnnualBudget, requests.Sum(r => r.EstimatedTotal));
    }

    // --------------------------------------------------------------- bütçe yönetimi ekranı

    /// <summary>Kullanım bu oranı geçince uyarı verilir (yüzde).</summary>
    public const decimal WarningPercent = 80m;

    /// <summary>Departmanların yıllık bütçe raporu; departman yöneticisi yalnızca kendi departmanını görür.</summary>
    public async Task<List<DepartmentBudgetReport>> GetReportAsync(int year)
    {
        var user = _session.RequireUser();
        var departments = await _departments.GetAllAsync();
        if (user.Role is UserRole.Personel or UserRole.DepartmanYoneticisi)
            departments = departments.Where(d => d.Id == user.DepartmentId).ToList();

        var requests = await _requests.Query()
            .Include(r => r.Items).ThenInclude(i => i.Product)
            .Where(r => r.RequestDate.Year == year
                        && (CommittedStatuses.Contains(r.Status) || r.Status == RequestStatus.OnayBekliyor))
            .ToListAsync();

        // Yılın ne kadarı geçti? Geçmiş yıllarda tamamı, gelecek yıllarda hiçbiri.
        var today = _clock.Today;
        var elapsed = year < today.Year ? 1m
            : year > today.Year ? 0m
            : (decimal)today.DayOfYear / (DateTime.IsLeapYear(year) ? 366 : 365);

        return departments
            .Select(d =>
            {
                var own = requests.Where(r => r.DepartmentId == d.Id).ToList();
                var committed = own.Where(r => CommittedStatuses.Contains(r.Status)).Sum(r => r.EstimatedTotal);
                var pending = own.Where(r => r.Status == RequestStatus.OnayBekliyor).Sum(r => r.EstimatedTotal);
                var forecast = elapsed == 0 ? committed : Math.Round(committed / elapsed, 2);
                return new DepartmentBudgetReport(d.Id, d.Code, d.Name, d.AnnualBudget, committed, pending, forecast);
            })
            .OrderByDescending(r => r.UsagePercent)
            .ToList();
    }

    /// <summary>Bir departmanın (ya da tümünün) ay ay taahhüt ettiği tutar ve yıl içindeki birikimli toplamı.</summary>
    public async Task<List<MonthlyBudgetUse>> GetMonthlyAsync(int year, int? departmentId = null)
    {
        var query = _requests.Query()
            .Include(r => r.Items).ThenInclude(i => i.Product)
            .Where(r => r.RequestDate.Year == year && CommittedStatuses.Contains(r.Status));
        if (departmentId is not null)
            query = query.Where(r => r.DepartmentId == departmentId);

        var requests = await query.ToListAsync();
        var result = new List<MonthlyBudgetUse>();
        decimal running = 0;
        for (var month = 1; month <= 12; month++)
        {
            var amount = requests.Where(r => r.RequestDate.Month == month).Sum(r => r.EstimatedTotal);
            running += amount;
            result.Add(new MonthlyBudgetUse(new DateTime(year, month, 1), amount, running));
        }
        return result;
    }

    /// <summary>Yıllık bütçeyi günceller (yalnızca yönetici).</summary>
    public async Task UpdateAnnualBudgetAsync(int departmentId, decimal amount)
    {
        _session.RequireRole(UserRole.Yonetici);
        if (amount < 0)
            throw new BusinessRuleException("Bütçe negatif olamaz.");

        var department = await _departments.GetByIdAsync(departmentId)
                         ?? throw new EntityNotFoundException("Departman", departmentId);
        department.AnnualBudget = amount;
        _departments.Update(department);
        await _departments.SaveChangesAsync();
    }
}

/// <summary>Bütçe ekranındaki bir departman satırı.</summary>
public sealed record DepartmentBudgetReport(
    int DepartmentId, string Code, string Department, decimal Budget, decimal Committed, decimal Pending, decimal Forecast)
{
    public decimal Remaining => Budget - Committed;

    /// <summary>Grafikte kalan pay (taahhüt ve bekleyenler düşüldükten sonra, negatif olmaz).</summary>
    public decimal Free => Math.Max(0, Budget - Committed - Pending);

    public string LevelText => Level switch { BudgetLevel.Exceeded => "Aşıldı", BudgetLevel.Warning => "Uyarı", _ => "Normal" };
    public decimal UsagePercent => Budget == 0 ? 0 : Math.Round(Committed / Budget * 100m, 1);

    /// <summary>Bekleyen talepler de onaylanırsa ulaşılacak kullanım.</summary>
    public decimal ProjectedPercent => Budget == 0 ? 0 : Math.Round((Committed + Pending) / Budget * 100m, 1);

    /// <summary>Bugünkü harcama hızıyla yıl sonunda ulaşılacak tutarın bütçeye oranı.</summary>
    public decimal ForecastPercent => Budget == 0 ? 0 : Math.Round(Forecast / Budget * 100m, 1);

    public BudgetLevel Level => UsagePercent >= 100 ? BudgetLevel.Exceeded
        : UsagePercent >= BudgetService.WarningPercent || ProjectedPercent >= 100 ? BudgetLevel.Warning
        : BudgetLevel.Normal;
}

public enum BudgetLevel
{
    Normal,
    Warning,
    Exceeded
}

public sealed record MonthlyBudgetUse(DateTime Month, decimal Amount, decimal Cumulative)
{
    public string Label => Month.ToString("MMM", new System.Globalization.CultureInfo("tr-TR"));
}
