using ProcureFlow.Entities.Common;
using ProcureFlow.Entities.Suppliers;

namespace ProcureFlow.Entities.Catalog;

public class Category : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }

    public ICollection<Product> Products { get; set; } = new List<Product>();

    /// <summary>Bu kategoride ürün sağlayan tedarikçiler (çoka-çok ilişki).</summary>
    public ICollection<Supplier> Suppliers { get; set; } = new List<Supplier>();

    public override string ToString() => Name;
}
