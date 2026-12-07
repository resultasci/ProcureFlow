namespace ProcureFlow.Entities.Documents;

public class InvoiceItem : LineItem
{
    public int InvoiceId { get; set; }
    public Invoice Invoice { get; set; } = null!;
}
