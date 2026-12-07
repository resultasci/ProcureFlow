using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProcureFlow.Entities.Suppliers;

namespace ProcureFlow.DataAccess.Configurations;

internal class SupplierConfiguration : IEntityTypeConfiguration<Supplier>
{
    public void Configure(EntityTypeBuilder<Supplier> b)
    {
        b.Property(x => x.CompanyName).HasMaxLength(200).IsRequired();
        b.Property(x => x.TaxNumber).HasMaxLength(11).IsRequired();
        b.Property(x => x.ContactName).HasMaxLength(100);
        b.Property(x => x.Email).HasMaxLength(150);
        b.Property(x => x.Phone).HasMaxLength(20);
        b.Property(x => x.City).HasMaxLength(50);
        b.Property(x => x.Address).HasMaxLength(500);
        b.Property(x => x.Rating).HasField("_rating").HasPrecision(3, 2);

        b.HasIndex(x => x.TaxNumber).IsUnique().HasFilter(ConfigurationExtensions.NotDeletedFilter);

        // Tedarikçi <-> Kategori çoka-çok ilişkisi, "SupplierCategories" ara tablosu ile.
        b.HasMany(x => x.Categories)
            .WithMany(c => c.Suppliers)
            .UsingEntity(j => j.ToTable("SupplierCategories"));
    }
}
