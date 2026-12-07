using ProcureFlow.Business.Notifications;
using ProcureFlow.Business.Services;
using ProcureFlow.Entities.Documents;
using ProcureFlow.Entities.Enums;
using ProcureFlow.Entities.Requests;
using ProcureFlow.Tests.Infrastructure;

namespace ProcureFlow.Tests.Business;

public class NotificationTests
{
    private static async Task<PurchaseRequest> PendingRequestAsync(TestEnvironment env, DateTime? neededBy = null)
    {
        var service = env.Get<PurchaseRequestService>();
        env.SignIn(env.ItStaff);
        var request = await service.CreateAsync(new PurchaseRequest
        {
            Title = "Klavye",
            NeededByDate = neededBy,
            Items = { new PurchaseRequestItem { ProductId = env.Mouse.Id, Quantity = 2 } }
        });
        await service.SubmitForApprovalAsync(request.Id);
        return request;
    }

    private static PurchaseOrder Order(TestEnvironment env, string no, OrderStatus status, DateTime? expected) => new()
    {
        DocumentNo = no,
        SupplierId = env.SupplierA.Id,
        Status = status,
        ExpectedDeliveryDate = expected,
        Items = { new PurchaseOrderItem { ProductId = env.Mouse.Id, Quantity = 1, UnitPrice = 100 } }
    };

    private static Invoice Invoice(TestEnvironment env, string no, PurchaseOrder order, DateTime due) => new()
    {
        DocumentNo = no,
        SupplierId = env.SupplierA.Id,
        PurchaseOrder = order,
        DueDate = due,
        Items = { new InvoiceItem { ProductId = env.Mouse.Id, Quantity = 1, UnitPrice = 1000, VatRate = 20 } }
    };

    [Fact]
    public async Task OnayBekleyenTalep_YalnizcaYetkiliYoneticiyeBildirilir()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await PendingRequestAsync(env);
        var service = env.Get<NotificationService>();

        env.SignIn(env.ItManager);
        Assert.Contains(await service.GetAsync(), n => n.Target == NotificationTarget.PurchaseRequests && n.Title.Contains("onayınızı bekliyor"));

        env.SignIn(env.HrManager); // başka departmanın yöneticisi
        Assert.DoesNotContain(await service.GetAsync(), n => n.Title.Contains("onayınızı bekliyor"));

        env.SignIn(env.ItStaff); // onay yetkisi yok
        Assert.DoesNotContain(await service.GetAsync(), n => n.Title.Contains("onayınızı bekliyor"));
    }

    [Fact]
    public async Task IhtiyacTarihiYaklasanTalep_KritikOlarakIsaretlenir()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await PendingRequestAsync(env, env.Clock.Today.AddDays(2));

        env.SignIn(env.ItManager);
        var notification = Assert.Single(await env.Get<NotificationService>().GetAsync(), n => n.Target == NotificationTarget.PurchaseRequests);
        Assert.Equal(NotificationSeverity.Critical, notification.Severity);
    }

    [Fact]
    public async Task FaturaVadesi_GecmisseKritik_YaklasiyorsaUyari_UzaksaBildirimYok()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var order = Order(env, "SIP-1", OrderStatus.TeslimAlindi, null);
        env.Db.AddRange(order,
            Invoice(env, "FTR-GECMIS", order, env.Clock.Today.AddDays(-3)),
            Invoice(env, "FTR-YAKIN", order, env.Clock.Today.AddDays(5)),
            Invoice(env, "FTR-UZAK", order, env.Clock.Today.AddDays(20)));
        await env.Db.SaveChangesAsync();

        env.SignIn(env.Buyer);
        var invoices = (await env.Get<NotificationService>().GetAsync()).Where(n => n.Target == NotificationTarget.Invoices).ToList();

        Assert.Equal(2, invoices.Count);
        Assert.Equal(NotificationSeverity.Critical, invoices.Single(n => n.Title.StartsWith("FTR-GECMIS")).Severity);
        Assert.Equal(NotificationSeverity.Warning, invoices.Single(n => n.Title.StartsWith("FTR-YAKIN")).Severity);
    }

    [Fact]
    public async Task KritikStok_SatinAlmaciyaTekOzetBildirimOlarakGelir()
    {
        await using var env = await TestEnvironment.CreateAsync(); // Laptop: stok 1, minimum 2

        env.SignIn(env.Buyer);
        var stock = Assert.Single(await env.Get<NotificationService>().GetAsync(), n => n.Target == NotificationTarget.Products);
        Assert.StartsWith("1 ürün", stock.Title);

        env.SignIn(env.ItStaff);
        Assert.DoesNotContain(await env.Get<NotificationService>().GetAsync(), n => n.Target == NotificationTarget.Products);
    }

    [Fact]
    public async Task GecikenSiparis_KritikBildirimUretir_TeslimAlinanUretmez()
    {
        await using var env = await TestEnvironment.CreateAsync();
        env.Db.AddRange(
            Order(env, "SIP-GEC", OrderStatus.TedarikciyeGonderildi, env.Clock.Today.AddDays(-2)),
            Order(env, "SIP-TAMAM", OrderStatus.TeslimAlindi, env.Clock.Today.AddDays(-2)));
        await env.Db.SaveChangesAsync();

        env.SignIn(env.Buyer);
        var late = Assert.Single(await env.Get<NotificationService>().GetAsync(), n => n.Target == NotificationTarget.PurchaseOrders);
        Assert.StartsWith("SIP-GEC", late.Title);
        Assert.Equal(NotificationSeverity.Critical, late.Severity);
    }

    [Fact]
    public async Task ReddedilenTalep_TalepSahibineBildirilir()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var request = await PendingRequestAsync(env);
        env.SignIn(env.ItManager);
        await env.Get<PurchaseRequestService>().RejectAsync(request.Id, "Bütçe dönemi kapandı");

        env.SignIn(env.ItStaff);
        var n = Assert.Single(await env.Get<NotificationService>().GetAsync());
        Assert.Contains("reddedildi", n.Title);
        Assert.Contains("Bütçe dönemi kapandı", n.Detail);
    }

    [Fact]
    public async Task Bildirimler_OnemDerecesineGoreSiralanir()
    {
        await using var env = await TestEnvironment.CreateAsync();
        env.Db.Add(Order(env, "SIP-GEC", OrderStatus.TedarikciyeGonderildi, env.Clock.Today.AddDays(-1)));
        await env.Db.SaveChangesAsync();

        env.SignIn(env.Buyer);
        var list = await env.Get<NotificationService>().GetAsync();

        Assert.True(list.Count >= 2);
        Assert.Equal(list.OrderByDescending(n => n.Severity).Select(n => n.Severity), list.Select(n => n.Severity));
        Assert.Equal(NotificationSeverity.Critical, list[0].Severity);
    }
}
