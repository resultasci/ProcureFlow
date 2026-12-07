using Microsoft.EntityFrameworkCore;
using ProcureFlow.DataAccess.Context;
using ProcureFlow.DataAccess.Repositories;
using ProcureFlow.Entities.Catalog;

namespace ProcureFlow.Tests.DataAccess;

public class DbContextTests
{
    private static ProcureFlowDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<ProcureFlowDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    [Fact]
    public async Task Ekleme_OlusturulmaZamaniniOtomatikDoldurur()
    {
        await using var context = CreateContext();
        var repo = new Repository<Category>(context);

        await repo.AddAsync(new Category { Name = "Kırtasiye" });
        await repo.SaveChangesAsync();

        var saved = await repo.GetAllAsync();
        Assert.Single(saved);
        Assert.NotEqual(default, saved[0].CreatedAt);
    }

    [Fact]
    public async Task Silme_KaydiYumusakSilerVeSorgulardanGizler()
    {
        await using var context = CreateContext();
        var repo = new Repository<Category>(context);
        var category = new Category { Name = "Elektronik" };
        await repo.AddAsync(category);
        await repo.SaveChangesAsync();

        repo.Remove(category);
        await repo.SaveChangesAsync();

        Assert.Empty(await repo.GetAllAsync());

        var raw = await context.Categories.IgnoreQueryFilters().SingleAsync();
        Assert.True(raw.IsDeleted);
        Assert.NotNull(raw.UpdatedAt);
    }
}
