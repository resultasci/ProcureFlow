using ProcureFlow.Entities.Enums;

namespace ProcureFlow.Entities.Documents;

/// <summary>Tedarikçiden gelen alış faturası.</summary>
public class Invoice : CommercialDocument<InvoiceItem>
{
    public int PurchaseOrderId { get; set; }
    public PurchaseOrder PurchaseOrder { get; set; } = null!;

    public DateTime DueDate { get; set; } = DateTime.Today.AddDays(30);
    public decimal PaidAmount { get; set; }
    public InvoiceStatus Status { get; set; } = InvoiceStatus.Odenmedi;

    public override string DocumentPrefix => "FTR";
    public override string DocumentTypeName => "Fatura";

    public decimal RemainingAmount => Math.Max(0, GrandTotal - PaidAmount);
    public bool IsOverdue(DateTime today) => Status != InvoiceStatus.Odendi && today.Date > DueDate.Date;
}
