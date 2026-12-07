namespace ProcureFlow.Entities.Documents;

public class PurchaseOrderItem : LineItem
{
    public int PurchaseOrderId { get; set; }
    public PurchaseOrder PurchaseOrder { get; set; } = null!;

    public decimal ReceivedQuantity { get; set; }

    public decimal RemainingQuantity => Math.Max(0, Quantity - ReceivedQuantity);
}
