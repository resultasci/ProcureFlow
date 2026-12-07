namespace ProcureFlow.Entities.Documents;

public class QuotationItem : LineItem
{
    public int QuotationId { get; set; }
    public Quotation Quotation { get; set; } = null!;

    /// <summary>Tedarikçinin bu satır için verdiği iskonto oranı (%).</summary>
    public decimal SupplierDiscountRate { get; set; }

    public override decimal DiscountRate => SupplierDiscountRate;
}
