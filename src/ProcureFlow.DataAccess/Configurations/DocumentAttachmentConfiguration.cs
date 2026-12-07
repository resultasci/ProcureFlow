using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProcureFlow.Entities.Documents;

namespace ProcureFlow.DataAccess.Configurations;

public class DocumentAttachmentConfiguration : IEntityTypeConfiguration<DocumentAttachment>
{
    public void Configure(EntityTypeBuilder<DocumentAttachment> b)
    {
        b.Property(x => x.EntityType).HasMaxLength(60).IsRequired();
        b.Property(x => x.FileName).HasMaxLength(260).IsRequired();
        b.Property(x => x.Note).HasMaxLength(300);
        b.Property(x => x.Content).IsRequired();
        b.HasIndex(x => new { x.EntityType, x.EntityId });
        b.HasOne(x => x.UploadedBy).WithMany().HasForeignKey(x => x.UploadedById).OnDelete(DeleteBehavior.Restrict);
    }
}
