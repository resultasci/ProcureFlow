using ProcureFlow.Entities.Enums;
using ProcureFlow.Entities.Requests;

namespace ProcureFlow.Entities.Documents;

/// <summary>Kabul edilen teklif üzerine tedarikçiye verilen satın alma siparişi.</summary>
public class PurchaseOrder : CommercialDocument<PurchaseOrderItem>
{
    public int? PurchaseRequestId { get; set; }
    public PurchaseRequest? PurchaseRequest { get; set; }

    public int? QuotationId { get; set; }
    public Quotation? Quotation { get; set; }

    public DateTime? ExpectedDeliveryDate { get; set; }

    /// <summary>Siparişin tamamının teslim alındığı an (tedarikçi performansı için).</summary>
    public DateTime? DeliveredAt { get; set; }
    public OrderStatus Status { get; set; } = OrderStatus.Olusturuldu;

    public ICollection<Invoice> Invoices { get; set; } = new List<Invoice>();

    public override string DocumentPrefix => "SIP";
    public override string DocumentTypeName => "Sipariş";

    public bool IsFullyReceived => Items.Count > 0 && Items.All(i => i.ReceivedQuantity >= i.Quantity);
}
