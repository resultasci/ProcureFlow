using Microsoft.EntityFrameworkCore;
using ProcureFlow.DataAccess.Context;

namespace ProcureFlow.Business.Seed;

/// <summary>Uygulama açılışında bekleyen migration'ları uygular ve gerekirse demo verisini yükler.</summary>
public sealed class DatabaseInitializer
{
    private readonly ProcureFlowDbContext _db;
    private readonly DemoDataSeeder _seeder;

    public DatabaseInitializer(ProcureFlowDbContext db, DemoDataSeeder seeder)
    {
        _db = db;
        _seeder = seeder;
    }

    public async Task InitializeAsync(bool seedDemoData)
    {
        await _db.Database.MigrateAsync();
        if (seedDemoData)
            await _seeder.SeedIfEmptyAsync();
    }
}
