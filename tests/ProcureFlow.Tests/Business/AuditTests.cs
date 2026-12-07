using Microsoft.EntityFrameworkCore;
using ProcureFlow.Business.Auditing;
using ProcureFlow.Business.Common;
using ProcureFlow.Business.Services;
using ProcureFlow.DataAccess.Auditing;
using ProcureFlow.Entities.Auditing;
using ProcureFlow.Entities.Requests;
using ProcureFlow.Tests.Infrastructure;

namespace ProcureFlow.Tests.Business;

/// <summary>EF Core ara katmanıyla otomatik tutulan hareket geçmişi.</summary>
public class AuditTests
{
    private static async Task<PurchaseRequest> CreateRequestAsync(TestEnvironment env)
    {
        env.SignIn(env.ItStaff);
        return await env.Get<PurchaseRequestService>().CreateAsync(new PurchaseRequest
        {
            Title = "Mouse",
            Items = { new PurchaseRequestItem { ProductId = env.Mouse.Id, Quantity = 2 } }
        });
    }

    [Fact]
    public async Task YeniKayit_KullaniciVeKayitAdiylaLoglanir()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var request = await CreateRequestAsync(env);

        var log = await env.Db.AuditLogs.SingleAsync(a => a.EntityType == "PurchaseRequest" && a.EntityId == request.Id);
        Assert.Equal(AuditAction.Eklendi, log.Action);
        Assert.Equal(env.ItStaff.Id, log.UserId);
        Assert.Equal(request.RequestNo, log.EntityLabel);
        Assert.Equal(env.Clock.Now, log.Timestamp);
    }

    [Fact]
    public async Task Guncelleme_YalnizcaDegisenAlanlariEskiVeYeniDegerleriyleYazar()
    {
        await using var env = await TestEnvironment.CreateAsync();
        env.SignIn(env.Admin);
        var products = env.Get<ProductService>();
        var product = await products.GetByIdAsync(env.Mouse.Id);
        product.EstimatedUnitPrice = 650m;
        await products.UpdateAsync(product);

        var log = await env.Db.AuditLogs.SingleAsync(a => a.EntityType == "Product" && a.Action == AuditAction.Guncellendi);
        Assert.Equal("EstimatedUnitPrice: 500,00 → 650,00", log.Changes);
        Assert.Equal("MS · Mouse", log.EntityLabel);
    }

    [Fact]
    public async Task Silme_YumusakSilmeOlarakLoglanir()
    {
        await using var env = await TestEnvironment.CreateAsync();
        env.SignIn(env.Admin);
        await env.Get<ProductService>().DeleteAsync(env.Mouse.Id);

        Assert.True(await env.Db.AuditLogs.AnyAsync(a => a.EntityType == "Product" && a.EntityId == env.Mouse.Id && a.Action == AuditAction.Silindi));
    }

    [Fact]
    public async Task ZamanCizelgesi_KalemVeImzaKayitlariniDaIcerir()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var request = await CreateRequestAsync(env);
        var service = env.Get<PurchaseRequestService>();
        await service.SubmitForApprovalAsync(request.Id);
        env.SignIn(env.ItManager);
        await service.ApproveAsync(request.Id);

        var timeline = await env.Get<AuditService>().GetTimelineAsync("PurchaseRequest", request.Id);

        Assert.Contains(timeline, e => e.EntityType == "PurchaseRequestItem");
        Assert.Contains(timeline, e => e.EntityType == "RequestApproval" && e.UserName == env.ItManager.FullName);
        Assert.Contains(timeline, e => e.Changes != null && e.Changes.Contains("Durum: Onay bekliyor → Onaylandı"));
        Assert.Contains(timeline, e => e.Changes != null && e.Changes.Contains($"Onaylayan: — → {env.ItManager.FullName}"));
    }

    [Fact]
    public async Task ParolaDegeri_LogaYazilmaz()
    {
        await using var env = await TestEnvironment.CreateAsync();
        env.SignIn(env.ItStaff);
        await env.Get<EmployeeService>().ChangePasswordAsync(env.ItStaff.Id, "Parola123", "YeniParola456");

        var log = await env.Db.AuditLogs.SingleAsync(a => a.EntityType == "Employee" && a.Action == AuditAction.Guncellendi);
        Assert.Equal("PasswordHash: değiştirildi", log.Changes);
    }

    [Fact]
    public async Task SuppressKapsami_LogYazdirmaz()
    {
        await using var env = await TestEnvironment.CreateAsync();
        using (AuditScope.Suppress())
            await CreateRequestAsync(env);

        Assert.False(await env.Db.AuditLogs.AnyAsync());
    }

    [Fact]
    public async Task SistemGecmisi_YalnizcaYoneticiyeAciktir()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await CreateRequestAsync(env);
        var audit = env.Get<AuditService>();

        await Assert.ThrowsAsync<BusinessRuleException>(() => audit.GetLogAsync(env.Clock.Today, env.Clock.Today.AddDays(1)));

        env.SignIn(env.Admin);
        var log = await audit.GetLogAsync(env.Clock.Today, env.Clock.Today.AddDays(1));
        Assert.NotEmpty(log);
        Assert.All(log, e => Assert.False(string.IsNullOrEmpty(e.EntityTypeText)));
    }
}
