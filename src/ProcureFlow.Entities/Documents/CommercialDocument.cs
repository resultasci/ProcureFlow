using ProcureFlow.Entities.Common;
using ProcureFlow.Entities.Suppliers;

namespace ProcureFlow.Entities.Documents;

/// <summary>
/// Tedarikçiyle yapılan ticari belgelerin (teklif, sipariş, fatura) generic soyut atası.
/// <typeparamref name="TItem"/> belgenin satır tipidir ve <see cref="LineItem"/> olmak zorundadır.
/// </summary>
public abstract class CommercialDocument<TItem> : BaseEntity
    where TItem : LineItem
{
    public string DocumentNo { get; set; } = string.Empty;
    public DateTime DocumentDate { get; set; } = DateTime.Today;
    public string? Notes { get; set; }

    public int SupplierId { get; set; }
    public Supplier Supplier { get; set; } = null!;

    public ICollection<TItem> Items { get; set; } = new List<TItem>();

    /// <summary>Belge numarası öneki (ör. "TKL"). Her belge türü kendisi belirler (çok biçimlilik).</summary>
    public abstract string DocumentPrefix { get; }

    /// <summary>Belgenin kullanıcıya gösterilen tür adı.</summary>
    public abstract string DocumentTypeName { get; }

    public decimal SubTotal => Items.Sum(i => i.NetAmount);
    public decimal DiscountTotal => Items.Sum(i => i.DiscountAmount);
    public decimal VatTotal => Items.Sum(i => i.VatAmount);
    public decimal GrandTotal => Items.Sum(i => i.LineTotal);

    public override string ToString() => $"{DocumentTypeName} {DocumentNo}";
}
