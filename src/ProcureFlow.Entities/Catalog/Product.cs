using ProcureFlow.Entities.Common;
using ProcureFlow.Entities.Enums;

namespace ProcureFlow.Entities.Catalog;

public class Product : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public UnitType Unit { get; set; } = UnitType.Adet;

    /// <summary>Bütçe planlaması için tahmini birim fiyat (KDV hariç).</summary>
    public decimal EstimatedUnitPrice { get; set; }

    public decimal StockQuantity { get; set; }
    public decimal MinimumStockLevel { get; set; }

    public int CategoryId { get; set; }
    public Category Category { get; set; } = null!;

    /// <summary>Stok kritik seviyenin altına düştü mü?</summary>
    public bool IsBelowMinimumStock => StockQuantity < MinimumStockLevel;

    public override string ToString() => $"{Code} - {Name}";
}
