using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProcureFlow.Entities.Documents;

namespace ProcureFlow.DataAccess.Configurations;

/// <summary>
/// Teklif, sipariş ve fatura için ortak eşleme kuralları. Alt sınıflar yalnızca kendilerine özgü
/// kuralları <see cref="ConfigureDocument"/> içinde ekler (Template Method deseni).
/// </summary>
internal abstract class CommercialDocumentConfiguration<TDocument, TItem> : IEntityTypeConfiguration<TDocument>
    where TDocument : CommercialDocument<TItem>
    where TItem : LineItem
{
    public void Configure(EntityTypeBuilder<TDocument> b)
    {
        b.Property(x => x.DocumentNo).HasMaxLength(30).IsRequired();
        b.Property(x => x.Notes).HasMaxLength(1000);
        b.HasIndex(x => x.DocumentNo).IsUnique();

        b.HasOne(x => x.Supplier).WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.Restrict);

        ConfigureDocument(b);
    }

    protected abstract void ConfigureDocument(EntityTypeBuilder<TDocument> b);
}

/// <summary>Tüm belge satırları için ortak eşleme kuralları.</summary>
internal abstract class LineItemConfiguration<TItem> : IEntityTypeConfiguration<TItem>
    where TItem : LineItem
{
    public void Configure(EntityTypeBuilder<TItem> b)
    {
        b.Property(x => x.Quantity).HasQuantityPrecision();
        b.Property(x => x.UnitPrice).HasMoneyPrecision();
        b.Property(x => x.VatRate).HasRatePrecision();
        b.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);

        ConfigureItem(b);
    }

    protected virtual void ConfigureItem(EntityTypeBuilder<TItem> b) { }
}

internal class QuotationConfiguration : CommercialDocumentConfiguration<Quotation, QuotationItem>
{
    protected override void ConfigureDocument(EntityTypeBuilder<Quotation> b)
    {
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(30);

        b.HasOne(x => x.PurchaseRequest).WithMany().HasForeignKey(x => x.PurchaseRequestId).OnDelete(DeleteBehavior.Restrict);

        b.HasMany(x => x.Items).WithOne(i => i.Quotation).HasForeignKey(i => i.QuotationId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal class QuotationItemConfiguration : LineItemConfiguration<QuotationItem>
{
    protected override void ConfigureItem(EntityTypeBuilder<QuotationItem> b)
        => b.Property(x => x.SupplierDiscountRate).HasRatePrecision();
}

internal class PurchaseOrderConfiguration : CommercialDocumentConfiguration<PurchaseOrder, PurchaseOrderItem>
{
    protected override void ConfigureDocument(EntityTypeBuilder<PurchaseOrder> b)
    {
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(30);

        b.HasOne(x => x.PurchaseRequest).WithMany().HasForeignKey(x => x.PurchaseRequestId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Quotation).WithMany().HasForeignKey(x => x.QuotationId).OnDelete(DeleteBehavior.Restrict);

        b.HasMany(x => x.Items).WithOne(i => i.PurchaseOrder).HasForeignKey(i => i.PurchaseOrderId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal class PurchaseOrderItemConfiguration : LineItemConfiguration<PurchaseOrderItem>
{
    protected override void ConfigureItem(EntityTypeBuilder<PurchaseOrderItem> b)
        => b.Property(x => x.ReceivedQuantity).HasQuantityPrecision();
}

internal class InvoiceConfiguration : CommercialDocumentConfiguration<Invoice, InvoiceItem>
{
    protected override void ConfigureDocument(EntityTypeBuilder<Invoice> b)
    {
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(30);
        b.Property(x => x.PaidAmount).HasMoneyPrecision();

        b.HasOne(x => x.PurchaseOrder).WithMany(o => o.Invoices).HasForeignKey(x => x.PurchaseOrderId).OnDelete(DeleteBehavior.Restrict);

        b.HasMany(x => x.Items).WithOne(i => i.Invoice).HasForeignKey(i => i.InvoiceId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal class InvoiceItemConfiguration : LineItemConfiguration<InvoiceItem> { }
