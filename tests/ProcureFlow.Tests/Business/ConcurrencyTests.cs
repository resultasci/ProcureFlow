using ProcureFlow.Business.Services;
using ProcureFlow.DataAccess.Common;
using ProcureFlow.Entities.Requests;
using ProcureFlow.Entities.Suppliers;
using ProcureFlow.Tests.Infrastructure;

namespace ProcureFlow.Tests.Business;

/// <summary>
/// İyimser eşzamanlılık. Bellek içi sağlayıcı rowversion üretmediği için "başkası değiştirdi" durumu,
/// kullanıcının elindeki sürümün veritabanındakinden farklı olmasıyla canlandırılır.
/// </summary>
public class ConcurrencyTests
{
    private static readonly byte[] StaleVersion = [0, 0, 0, 0, 0, 0, 0, 42];

    [Fact]
    public async Task EskiSurumleKaydetme_AnlasilirHatayaCevrilir()
    {
        await using var env = await TestEnvironment.CreateAsync();
        env.SignIn(env.Admin);
        var service = env.Get<SupplierService>();

        var stale = new Supplier
        {
            Id = env.SupplierA.Id, CompanyName = "Başkasının üzerine yazan", TaxNumber = env.SupplierA.TaxNumber,
            Email = env.SupplierA.Email, Rating = env.SupplierA.Rating, RowVersion = StaleVersion
        };
        env.Db.ChangeTracker.Clear();

        var ex = await Assert.ThrowsAsync<ConcurrencyConflictException>(() => service.UpdateAsync(stale));
        Assert.Contains(nameof(Supplier), ex.EntityNames);
        Assert.Contains("başka bir kullanıcı", ex.Message);

        // Çakışan kayıt izlemeden çıkarıldığı için yeniden okuma veritabanındaki hâli getirir.
        Assert.NotEqual("Başkasının üzerine yazan", (await service.GetByIdAsync(env.SupplierA.Id)).CompanyName);
    }

    [Fact]
    public async Task TalepDuzenleme_EskiSurumuReddeder_GuncelSurumuKabulEder()
    {
        await using var env = await TestEnvironment.CreateAsync();
        env.SignIn(env.ItStaff);
        var requests = env.Get<PurchaseRequestService>();
        var created = await requests.CreateAsync(new PurchaseRequest
        {
            Title = "Ekip donanımı",
            Items = { new PurchaseRequestItem { ProductId = env.Mouse.Id, Quantity = 2 } }
        });

        var current = await requests.GetDetailAsync(created.Id);
        var edit = new PurchaseRequest
        {
            Id = current.Id, Title = "Güncel başlık", RowVersion = current.RowVersion,
            Items = { new PurchaseRequestItem { Id = current.Items.Single().Id, ProductId = env.Mouse.Id, Quantity = 3 } }
        };
        await requests.UpdateAsync(edit);
        Assert.Equal("Güncel başlık", (await requests.GetDetailAsync(created.Id)).Title);

        edit.Title = "Eski ekrandan kaydedilen";
        edit.RowVersion = StaleVersion;
        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => requests.UpdateAsync(edit));
        Assert.Equal("Güncel başlık", (await requests.GetDetailAsync(created.Id)).Title);
    }
}
