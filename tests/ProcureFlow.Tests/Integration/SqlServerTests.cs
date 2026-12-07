using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ProcureFlow.Business.Common;
using ProcureFlow.Business.DependencyInjection;
using ProcureFlow.Business.Seed;
using ProcureFlow.Business.Services;
using ProcureFlow.DataAccess.Common;
using ProcureFlow.DataAccess.Context;
using ProcureFlow.Entities.Enums;

namespace ProcureFlow.Tests.Integration;

/// <summary>LocalDB erişilebilirse çalışır, yoksa "atlandı" olarak raporlanır.</summary>
public sealed class SqlServerFactAttribute : FactAttribute
{
    public const string Server = @"(localdb)\MSSQLLocalDB";
    private static readonly Lazy<bool> Available = new(() =>
    {
        try
        {
            using var c = new SqlConnection($"Server={Server};Database=master;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=10");
            c.Open();
            return true;
        }
        catch (SqlException) { return false; }
    });

    public SqlServerFactAttribute()
    {
        if (!Available.Value) Skip = "SQL Server LocalDB bu bilgisayarda bulunamadı.";
    }
}

/// <summary>
/// Gerçek SQL Server üzerinde uçtan uca testler: migration'lar, demo verisi, rowversion ile eşzamanlılık,
/// varbinary ekler ve BACKUP komutu. Her test sınıfı geçici bir veritabanı oluşturur ve sonunda siler.
/// </summary>
public sealed class SqlServerTests : IAsyncLifetime
{
    private readonly string _database = "ProcureFlowTest_" + Guid.NewGuid().ToString("N")[..10];
    private ServiceProvider _services = null!;
    private string ConnectionString => $"Server={SqlServerFactAttribute.Server};Database={_database};Trusted_Connection=True;TrustServerCertificate=True";

    public async Task InitializeAsync()
    {
        var services = new ServiceCollection();
        services.AddProcureFlow(ConnectionString);
        _services = services.BuildServiceProvider();
        if (new SqlServerFactAttribute().Skip is not null) return;

        using var scope = _services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync(seedDemoData: true);
        var admin = await scope.ServiceProvider.GetRequiredService<ProcureFlowDbContext>().Employees.AsNoTracking().FirstAsync(e => e.Role == UserRole.Yonetici);
        _services.GetRequiredService<UserSession>().SignIn(admin);
    }

    public async Task DisposeAsync()
    {
        await _services.DisposeAsync();
        if (new SqlServerFactAttribute().Skip is not null) return;
        SqlConnection.ClearAllPools();
        await using var c = new SqlConnection($"Server={SqlServerFactAttribute.Server};Database=master;Trusted_Connection=True;TrustServerCertificate=True");
        await c.OpenAsync();
        await using var cmd = c.CreateCommand();
        cmd.CommandText = $"IF DB_ID('{_database}') IS NOT NULL BEGIN ALTER DATABASE [{_database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_database}]; END";
        await cmd.ExecuteNonQueryAsync();
    }

    [SqlServerFact]
    public async Task Migrationlar_ModelleUyumlu_DemoVerisiYuklenir()
    {
        using var scope = _services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ProcureFlowDbContext>();
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.False(db.Database.HasPendingModelChanges(), "Modelde migration'ı oluşturulmamış değişiklik var.");
        Assert.True(await db.PurchaseRequests.CountAsync() > 10);
        Assert.True(await db.AuditLogs.CountAsync() == 0, "Demo verisi denetim kaydı üretmemeli.");
    }

    [SqlServerFact]
    public async Task IkiKullaniciAyniKaydiDuzenlerse_IkinciKaydetmeReddedilir()
    {
        using var first = _services.CreateScope();
        using var second = _services.CreateScope();
        var a = first.ServiceProvider.GetRequiredService<SupplierService>();
        var b = second.ServiceProvider.GetRequiredService<SupplierService>();
        var id = (await a.GetAllAsync()).First().Id;

        var copyA = await a.GetByIdAsync(id);
        var copyB = await b.GetByIdAsync(id);
        Assert.NotNull(copyA.RowVersion);

        copyA.Phone = "0212 000 00 01";
        await a.UpdateAsync(copyA);

        copyB.Phone = "0212 000 00 02";
        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => b.UpdateAsync(copyB));

        using var check = _services.CreateScope();
        Assert.Equal("0212 000 00 01", (await check.ServiceProvider.GetRequiredService<SupplierService>().GetByIdAsync(id)).Phone);
    }

    [SqlServerFact]
    public async Task Ek_VarbinaryOlarakSaklanir_YedekAlinir()
    {
        using var scope = _services.CreateScope();
        var attachments = scope.ServiceProvider.GetRequiredService<AttachmentService>();
        var content = Enumerable.Range(0, 300_000).Select(i => (byte)(i % 251)).ToArray();
        var added = await attachments.AddAsync("Invoice", 1, "fatura.pdf", content);
        Assert.Equal(content, (await attachments.GetContentAsync(added.Id)).Content);

        var folder = Path.Combine(Path.GetTempPath(), "ProcureFlowTestBackups", _database);
        try
        {
            var backup = await scope.ServiceProvider.GetRequiredService<BackupService>().BackupAsync(folder);
            Assert.True(File.Exists(backup.Path));
            Assert.True(backup.SizeBytes > 1_000_000);
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }
}
