using ProcureFlow.Business.Common;
using ProcureFlow.Business.Notifications;
using ProcureFlow.Business.Services;
using ProcureFlow.Entities.Requests;
using ProcureFlow.Tests.Infrastructure;

namespace ProcureFlow.Tests.Business;

/// <summary>Bütçe yönetimi. BT bütçesi 100.000 ₺, Laptop 30.000 ₺; test saati 7 Aralık.</summary>
public class BudgetTests
{
    private static async Task<PurchaseRequest> RequestAsync(TestEnvironment env, decimal laptops, bool approve)
    {
        var service = env.Get<PurchaseRequestService>();
        env.SignIn(env.ItStaff);
        var request = await service.CreateAsync(new PurchaseRequest
        {
            Title = "Laptop",
            Items = { new PurchaseRequestItem { ProductId = env.Laptop.Id, Quantity = laptops } }
        });
        await service.SubmitForApprovalAsync(request.Id);
        if (approve)
        {
            env.SignIn(env.Admin);
            await service.ApproveAsync(request.Id);
        }
        return request;
    }

    [Fact]
    public async Task Rapor_TaahhutBekleyenVeKalaniAyriHesaplar()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await RequestAsync(env, 1, approve: true);   // 30.000 onaylı
        await RequestAsync(env, 1, approve: false);  // 30.000 bekliyor

        env.SignIn(env.Admin);
        var it = (await env.Get<BudgetService>().GetReportAsync(2026)).Single(r => r.DepartmentId == env.It.Id);

        Assert.Equal(30_000m, it.Committed);
        Assert.Equal(30_000m, it.Pending);
        Assert.Equal(70_000m, it.Remaining);
        Assert.Equal(40_000m, it.Free);
        Assert.Equal(30m, it.UsagePercent);
        Assert.Equal(60m, it.ProjectedPercent);
        Assert.Equal(BudgetLevel.Normal, it.Level);
    }

    [Fact]
    public async Task YuzdeSeksenUzeri_UyariSeviyesindedir()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await RequestAsync(env, 3, approve: true); // 90.000 / 100.000

        env.SignIn(env.Admin);
        var it = (await env.Get<BudgetService>().GetReportAsync(2026)).Single(r => r.DepartmentId == env.It.Id);
        Assert.Equal(BudgetLevel.Warning, it.Level);
    }

    [Fact]
    public async Task YilSonuTahmini_HarcamaHizinaGoreHesaplanir()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await RequestAsync(env, 1, approve: true); // 30.000, yılın 341. günü

        env.SignIn(env.Admin);
        var it = (await env.Get<BudgetService>().GetReportAsync(2026)).Single(r => r.DepartmentId == env.It.Id);
        Assert.Equal(Math.Round(30_000m / (341m / 365m), 2), it.Forecast);

        // Geçmiş yıl tamamlanmıştır: tahmin, gerçekleşenin kendisidir.
        var lastYear = (await env.Get<BudgetService>().GetReportAsync(2025)).Single(r => r.DepartmentId == env.It.Id);
        Assert.Equal(lastYear.Committed, lastYear.Forecast);
    }

    [Fact]
    public async Task DepartmanYoneticisi_YalnizcaKendiDepartmaniniGorur()
    {
        await using var env = await TestEnvironment.CreateAsync();
        env.SignIn(env.HrManager);
        var report = await env.Get<BudgetService>().GetReportAsync(2026);
        Assert.Equal(env.Hr.Id, Assert.Single(report).DepartmentId);
    }

    [Fact]
    public async Task AylikRapor_BirikimliToplamiTutar()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await RequestAsync(env, 1, approve: true);

        var monthly = await env.Get<BudgetService>().GetMonthlyAsync(2026, env.It.Id);
        Assert.Equal(12, monthly.Count);
        Assert.Equal(30_000m, monthly[11].Amount);
        Assert.Equal(30_000m, monthly[11].Cumulative);
        Assert.Equal(0m, monthly[10].Cumulative);
    }

    [Fact]
    public async Task ButceGuncelleme_YalnizcaYoneticiYapabilir()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var budgets = env.Get<BudgetService>();

        env.SignIn(env.ItManager);
        await Assert.ThrowsAsync<BusinessRuleException>(() => budgets.UpdateAnnualBudgetAsync(env.It.Id, 200_000m));

        env.SignIn(env.Admin);
        await Assert.ThrowsAsync<BusinessRuleException>(() => budgets.UpdateAnnualBudgetAsync(env.It.Id, -1m));
        await budgets.UpdateAnnualBudgetAsync(env.It.Id, 200_000m);
        Assert.Equal(200_000m, (await budgets.GetStatusAsync(env.It.Id)).AnnualBudget);
    }

    [Fact]
    public async Task EsikAsimi_YoneticiyeBildirilir()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await RequestAsync(env, 3, approve: true);

        env.SignIn(env.ItManager);
        var n = Assert.Single(await env.Get<NotificationService>().GetAsync(), x => x.Target == NotificationTarget.Budgets);
        Assert.Equal(NotificationSeverity.Warning, n.Severity);
        Assert.Equal(env.It.Id, n.EntityId);

        env.SignIn(env.HrManager); // başka departman: uyarı görmez
        Assert.DoesNotContain(await env.Get<NotificationService>().GetAsync(), x => x.Target == NotificationTarget.Budgets);
    }
}
