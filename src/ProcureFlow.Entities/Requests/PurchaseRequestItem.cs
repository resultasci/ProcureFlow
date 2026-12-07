using ProcureFlow.Entities.Catalog;
using ProcureFlow.Entities.Common;

namespace ProcureFlow.Entities.Requests;

public class PurchaseRequestItem : BaseEntity
{
    public int PurchaseRequestId { get; set; }
    public PurchaseRequest PurchaseRequest { get; set; } = null!;

    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;

    public decimal Quantity { get; set; }
    public string? Note { get; set; }

    public decimal EstimatedLineTotal => Product is null ? 0 : Quantity * Product.EstimatedUnitPrice;
}
