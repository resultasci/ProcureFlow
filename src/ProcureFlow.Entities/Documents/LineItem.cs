using ProcureFlow.Entities.Catalog;
using ProcureFlow.Entities.Common;

namespace ProcureFlow.Entities.Documents;

/// <summary>
/// Teklif, sipariş ve fatura satırlarının ortak soyut atası.
/// Tutar hesaplamaları tek yerde tanımlanır; alt sınıflar gerekirse <see cref="DiscountRate"/> ile özelleştirir.
/// </summary>
public abstract class LineItem : BaseEntity
{
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;

    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }

    /// <summary>KDV oranı, yüzde olarak (ör. 20).</summary>
    public decimal VatRate { get; set; } = 20m;

    /// <summary>Satıra uygulanan indirim oranı, yüzde olarak. Varsayılan sıfır.</summary>
    public virtual decimal DiscountRate => 0m;

    public decimal GrossAmount => Quantity * UnitPrice;
    public decimal DiscountAmount => Math.Round(GrossAmount * DiscountRate / 100m, 2);
    public decimal NetAmount => GrossAmount - DiscountAmount;
    public decimal VatAmount => Math.Round(NetAmount * VatRate / 100m, 2);
    public decimal LineTotal => NetAmount + VatAmount;
}
