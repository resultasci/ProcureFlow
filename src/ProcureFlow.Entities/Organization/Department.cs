using ProcureFlow.Entities.Common;

namespace ProcureFlow.Entities.Organization;

public class Department : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;

    /// <summary>Departmanın yıllık satın alma bütçesi (TL).</summary>
    public decimal AnnualBudget { get; set; }

    public ICollection<Employee> Employees { get; set; } = new List<Employee>();

    public override string ToString() => Name;
}
