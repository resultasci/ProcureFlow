using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ProcureFlow.DataAccess.Context;

/// <summary>
/// "dotnet ef" komutlarının (migration oluşturma vb.) DbContext'i oluşturabilmesi için kullanılır.
/// Bağlantı dizesi PROCUREFLOW_CONNECTION ortam değişkeninden okunur; yoksa yerel LocalDB kullanılır.
/// </summary>
public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<ProcureFlowDbContext>
{
    public const string DefaultConnectionString =
        @"Server=(localdb)\MSSQLLocalDB;Database=ProcureFlowDb;Trusted_Connection=True;TrustServerCertificate=True";

    public ProcureFlowDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("PROCUREFLOW_CONNECTION")
                               ?? DefaultConnectionString;

        var options = new DbContextOptionsBuilder<ProcureFlowDbContext>()
            .UseSqlServer(connectionString)
            .Options;

        return new ProcureFlowDbContext(options);
    }
}
