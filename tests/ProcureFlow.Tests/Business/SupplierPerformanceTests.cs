using ProcureFlow.Business.Common;
using ProcureFlow.Business.Notifications;
using ProcureFlow.Business.Services;
using ProcureFlow.Entities.Documents;
using ProcureFlow.Entities.Enums;
using ProcureFlow.Tests.Infrastructure;

namespace ProcureFlow.Tests.Business;

/// <summary>Tedarikçi performans karnesi ve otomatik puan.</summary>
public class SupplierPerformanceTests
{
    private static PurchaseOrder Order(TestEnvironment env, int supplierId, OrderStatus status, int delayDays, decimal unitPrice = 500m, int daysAgo = 30)
    {
        var expected = env.Clock.Today.AddDays(-daysAgo);
        return new PurchaseOrder
        {
            DocumentNo = $"SIP-{Guid.NewGuid():N}"[..12],
            DocumentDate = expected.AddDays(-5),
            SupplierId = supplierId,
            Status = status,
            ExpectedDeliveryDate = expected,
            DeliveredAt = status == OrderStatus.TeslimAlindi ? expected.AddDays(delayDays) : null,
            Items = { new PurchaseOrderItem { ProductId = env.Mouse.Id, Quantity = 10, UnitPrice = unitPrice, ReceivedQuantity = status == OrderStatus.TeslimAlindi ? 10 : 0 } }
        };
    }

    private static Quotation Quote(TestEnvironment env, int supplierId, decimal unitPrice, QuotationStatus status) => new()
    {
        DocumentNo = $"TKL-{Guid.NewGuid():N}"[..12],
        DocumentDate = env.Clock.Today.AddDays(-40),
        SupplierId = supplierId,
        PurchaseRequestId = 0,
        Status = status,
        Items = { new QuotationItem { ProductId = env.Mouse.Id, Quantity = 10, UnitPrice = unitPrice } }
    };

    private static async Task SeedAsync(TestEnvironment env)
    {
        var request = new ProcureFlow.Entities.Requests.PurchaseRequest
        {
            RequestNo = "TLP-T", Title = "Test", RequesterId = env.ItStaff.Id, DepartmentId = env.It.Id, Status = RequestStatus.Tamamlandi
        };
        env.Db.Add(request);
        await env.Db.SaveChangesAsync();

        // Alfa: 3 teslimat, hepsi zamanında, piyasa fiyatında.  Beta: 3 teslimatın hepsi geç, 1 iptal, %20 pahalı.
        env.Db.AddRange(
            Order(env, env.SupplierA.Id, OrderStatus.TeslimAlindi, 0),
            Order(env, env.SupplierA.Id, OrderStatus.TeslimAlindi, -1),
            Order(env, env.SupplierA.Id, OrderStatus.TeslimAlindi, 0),
            Order(env, env.SupplierB.Id, OrderStatus.TeslimAlindi, 4, 600m),
            Order(env, env.SupplierB.Id, OrderStatus.TeslimAlindi, 2, 600m),
            Order(env, env.SupplierB.Id, OrderStatus.TeslimAlindi, 1, 600m),
            Order(env, env.SupplierB.Id, OrderStatus.IptalEdildi, 0, 600m));
        foreach (var q in new[] { Quote(env, env.SupplierA.Id, 500m, QuotationStatus.KabulEdildi), Quote(env, env.SupplierB.Id, 500m, QuotationStatus.Reddedildi) })
        {
            q.PurchaseRequestId = request.Id;
            env.Db.Add(q);
        }
        await env.Db.SaveChangesAsync();
    }

    [Fact]
    public async Task Karne_TeslimFiyatVeIptalOranlariniHesaplar()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await SeedAsync(env);
        env.SignIn(env.Buyer);

        var card = await env.Get<SupplierPerformanceService>().GetScorecardAsync();
        var alfa = card.Single(s => s.SupplierId == env.SupplierA.Id);
        var beta = card.Single(s => s.SupplierId == env.SupplierB.Id);

        Assert.Equal(100m, alfa.OnTimeRate);
        Assert.Equal(0m, alfa.PriceDeviationPercent);
        Assert.Equal(100m, alfa.WinRate);

        Assert.Equal(0m, beta.OnTimeRate);
        Assert.Equal(2.3m, beta.AverageDelayDays);
        Assert.Equal(20m, beta.PriceDeviationPercent);
        Assert.Equal(25m, beta.CancelRate);
        Assert.Equal(0m, beta.WinRate);
    }

    [Fact]
    public async Task OtomatikPuan_IyiTedarikciyiOneCikarir()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await SeedAsync(env);
        env.SignIn(env.Buyer);

        var card = await env.Get<SupplierPerformanceService>().GetScorecardAsync();
        var alfa = card.Single(s => s.SupplierId == env.SupplierA.Id);
        var beta = card.Single(s => s.SupplierId == env.SupplierB.Id);

        // Bayes düzeltmeli oranlar: teslim (gözlenen + 1,6) / (n + 2), iptal (gözlenen + 0,1) / (sipariş + 2).
        // Alfa: 0,45·(4,6/5) + 0,25·0,75 + 0,30·(1 − 0,1/5) = 0,8955 → 4,5 (A)
        Assert.Equal(4.5m, alfa.Score);
        Assert.Equal("A", alfa.Grade);
        // Beta: 0,45·(1,6/5) + 0,25·0,25 + 0,30·(1 − 1,1/6) = 0,4515 → 2,3 (D)
        Assert.Equal(2.3m, beta.Score);
        Assert.Equal("D", beta.Grade);
        Assert.Equal(env.SupplierA.Id, card[0].SupplierId);
    }

    [Fact]
    public async Task YetersizVeri_PuanUretmez()
    {
        await using var env = await TestEnvironment.CreateAsync();
        env.Db.Add(Order(env, env.SupplierA.Id, OrderStatus.TeslimAlindi, 0));
        await env.Db.SaveChangesAsync();
        env.SignIn(env.Buyer);

        var alfa = (await env.Get<SupplierPerformanceService>().GetScorecardAsync()).Single(s => s.SupplierId == env.SupplierA.Id);
        Assert.False(alfa.HasEnoughData);
        Assert.Null(alfa.Score);
        Assert.Equal("—", alfa.Grade);
    }

    [Fact]
    public async Task SuresiGecenAcikSiparis_GecTeslimSayilir()
    {
        await using var env = await TestEnvironment.CreateAsync();
        env.Db.AddRange(
            Order(env, env.SupplierA.Id, OrderStatus.TeslimAlindi, 0),
            Order(env, env.SupplierA.Id, OrderStatus.TedarikciyeGonderildi, 0, daysAgo: 3));
        await env.Db.SaveChangesAsync();
        env.SignIn(env.Buyer);

        var alfa = (await env.Get<SupplierPerformanceService>().GetScorecardAsync()).Single(s => s.SupplierId == env.SupplierA.Id);
        Assert.Equal(1, alfa.LateOpenOrders);
        Assert.Equal(50m, alfa.OnTimeRate);
    }

    [Fact]
    public async Task PuanlariUygula_TedarikciPuaniniGunceller_YetkiIster()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await SeedAsync(env);
        var service = env.Get<SupplierPerformanceService>();

        env.SignIn(env.ItStaff);
        await Assert.ThrowsAsync<BusinessRuleException>(() => service.ApplyScoresAsync());

        env.SignIn(env.Buyer);
        Assert.Equal(1, await service.ApplyScoresAsync()); // Alfa zaten 4,5; yalnızca Beta değişir
        Assert.Equal(4.5m, (await env.Get<SupplierService>().GetByIdAsync(env.SupplierA.Id)).Rating);
        Assert.Equal(2.3m, (await env.Get<SupplierService>().GetByIdAsync(env.SupplierB.Id)).Rating);
    }

    [Fact]
    public async Task DusukPerformans_SatinAlmaciyaBildirilir()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await SeedAsync(env);

        env.SignIn(env.Buyer);
        var n = Assert.Single(await env.Get<NotificationService>().GetAsync(), x => x.Target == NotificationTarget.Suppliers);
        Assert.Equal(env.SupplierB.Id, n.EntityId);
    }

    [Fact]
    public async Task MalKabul_TeslimZamaniniKaydeder()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var order = Order(env, env.SupplierA.Id, OrderStatus.TedarikciyeGonderildi, 0);
        env.Db.Add(order);
        await env.Db.SaveChangesAsync();
        env.SignIn(env.Buyer);

        var orders = env.Get<PurchaseOrderService>();
        var item = order.Items.Single();
        await orders.ReceiveGoodsAsync(order.Id, new Dictionary<int, decimal> { [item.Id] = 4 });
        Assert.Null((await orders.GetDetailAsync(order.Id)).DeliveredAt); // kısmi teslim

        await orders.ReceiveGoodsAsync(order.Id, new Dictionary<int, decimal> { [item.Id] = 6 });
        Assert.Equal(env.Clock.Now, (await orders.GetDetailAsync(order.Id)).DeliveredAt);
    }
}
