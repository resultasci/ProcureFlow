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

    public BudgetService(IRepository<Department> departments, IRepository<PurchaseRequest> requests, IDateTimeProvider clock)
    {
        _departments = departments;
        _requests = requests;
        _clock = clock;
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
}
