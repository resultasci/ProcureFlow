using ProcureFlow.Entities.Enums;
using ProcureFlow.Entities.Requests;

namespace ProcureFlow.Entities.Documents;

/// <summary>Bir satın alma talebine tedarikçiden gelen fiyat teklifi.</summary>
public class Quotation : CommercialDocument<QuotationItem>
{
    public int PurchaseRequestId { get; set; }
    public PurchaseRequest PurchaseRequest { get; set; } = null!;

    public DateTime ValidUntil { get; set; } = DateTime.Today.AddDays(15);
    public int DeliveryDays { get; set; }
    public QuotationStatus Status { get; set; } = QuotationStatus.Beklemede;

    public override string DocumentPrefix => "TKL";
    public override string DocumentTypeName => "Teklif";

    public bool IsExpired(DateTime today) => today.Date > ValidUntil.Date;
}
