using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using ProcureFlow.DataAccess.Common;
using ProcureFlow.Entities.Auditing;
using ProcureFlow.Entities.Catalog;
using ProcureFlow.Entities.Common;
using ProcureFlow.Entities.Documents;
using ProcureFlow.Entities.Organization;
using ProcureFlow.Entities.Requests;
using ProcureFlow.Entities.Suppliers;

namespace ProcureFlow.DataAccess.Context;

public class ProcureFlowDbContext : DbContext
{
    public ProcureFlowDbContext(DbContextOptions<ProcureFlowDbContext> options) : base(options) { }

    public DbSet<Department> Departments => Set<Department>();
    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<PurchaseRequest> PurchaseRequests => Set<PurchaseRequest>();
    public DbSet<PurchaseRequestItem> PurchaseRequestItems => Set<PurchaseRequestItem>();
    public DbSet<RequestApproval> RequestApprovals => Set<RequestApproval>();
    public DbSet<Quotation> Quotations => Set<Quotation>();
    public DbSet<QuotationItem> QuotationItems => Set<QuotationItem>();
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<PurchaseOrderItem> PurchaseOrderItems => Set<PurchaseOrderItem>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<InvoiceItem> InvoiceItems => Set<InvoiceItem>();
    public DbSet<DocumentAttachment> Attachments => Set<DocumentAttachment>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ProcureFlowDbContext).Assembly);
        ApplySoftDeleteFilter(modelBuilder);
        ApplyRowVersion(modelBuilder);
    }

    /// <summary>Tüm temel varlıklara iyimser eşzamanlılık için rowversion sütunu ekler.</summary>
    private static void ApplyRowVersion(ModelBuilder modelBuilder)
    {
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            if (!typeof(BaseEntity).IsAssignableFrom(entityType.ClrType) || entityType.BaseType is not null)
                continue;
            modelBuilder.Entity(entityType.ClrType).Property(nameof(BaseEntity.RowVersion)).IsRowVersion();
        }
    }

    /// <summary>Silindi olarak işaretlenen kayıtları tüm sorgulardan otomatik olarak gizler.</summary>
    private static void ApplySoftDeleteFilter(ModelBuilder modelBuilder)
    {
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            if (!typeof(ISoftDeletable).IsAssignableFrom(entityType.ClrType) || entityType.BaseType is not null)
                continue;

            // e => !e.IsDeleted
            var parameter = Expression.Parameter(entityType.ClrType, "e");
            var body = Expression.Not(Expression.Property(parameter, nameof(ISoftDeletable.IsDeleted)));
            entityType.SetQueryFilter(Expression.Lambda(body, parameter));
        }
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ApplyAuditAndSoftDelete();
        try { return base.SaveChanges(acceptAllChangesOnSuccess); }
        catch (DbUpdateConcurrencyException ex) { throw Conflict(ex); }
    }

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ApplyAuditAndSoftDelete();
        try { return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken); }
        catch (DbUpdateConcurrencyException ex) { throw Conflict(ex); }
    }

    /// <summary>
    /// Çakışan kayıtları izlemeden çıkarır (bir sonraki okuma veritabanındaki güncel hâli getirir)
    /// ve kullanıcıya anlaşılır bir hata fırlatır.
    /// </summary>
    private ConcurrencyConflictException Conflict(DbUpdateConcurrencyException ex)
    {
        var names = ex.Entries.Select(e => e.Metadata.ClrType.Name).Distinct().ToList();
        foreach (var entry in ex.Entries) entry.State = EntityState.Detached;
        return new ConcurrencyConflictException(names, ex);
    }

    /// <summary>Oluşturma/güncelleme zamanlarını doldurur, silme işlemlerini yumuşak silmeye çevirir.</summary>
    private void ApplyAuditAndSoftDelete()
    {
        var now = DateTime.Now;

        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.Entity is IAuditable auditable)
            {
                if (entry.State == EntityState.Added)
                    auditable.CreatedAt = now;
                else if (entry.State == EntityState.Modified)
                    auditable.UpdatedAt = now;
            }

            if (entry.State == EntityState.Deleted && entry.Entity is ISoftDeletable softDeletable)
            {
                entry.State = EntityState.Modified;
                softDeletable.IsDeleted = true;
                if (entry.Entity is IAuditable a) a.UpdatedAt = now;
            }
        }
    }
}
