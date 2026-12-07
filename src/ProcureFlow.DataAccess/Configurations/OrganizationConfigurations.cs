using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProcureFlow.Entities.Organization;

namespace ProcureFlow.DataAccess.Configurations;

internal class DepartmentConfiguration : IEntityTypeConfiguration<Department>
{
    public void Configure(EntityTypeBuilder<Department> b)
    {
        b.Property(x => x.Code).HasMaxLength(10).IsRequired();
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.Property(x => x.AnnualBudget).HasMoneyPrecision();
        b.HasIndex(x => x.Code).IsUnique().HasFilter(ConfigurationExtensions.NotDeletedFilter);
    }
}

internal class EmployeeConfiguration : IEntityTypeConfiguration<Employee>
{
    public void Configure(EntityTypeBuilder<Employee> b)
    {
        b.Property(x => x.FirstName).HasMaxLength(50).IsRequired();
        b.Property(x => x.LastName).HasMaxLength(50).IsRequired();
        b.Property(x => x.Email).HasMaxLength(150).IsRequired();
        b.Property(x => x.Phone).HasMaxLength(20);
        b.Property(x => x.Username).HasMaxLength(50).IsRequired();
        b.Property(x => x.PasswordHash).HasMaxLength(200).IsRequired();
        b.Property(x => x.Role).HasConversion<string>().HasMaxLength(30);

        b.HasIndex(x => x.Username).IsUnique().HasFilter(ConfigurationExtensions.NotDeletedFilter);

        b.HasOne(x => x.Department)
            .WithMany(d => d.Employees)
            .HasForeignKey(x => x.DepartmentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
