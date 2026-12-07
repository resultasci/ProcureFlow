using ProcureFlow.Business.Approvals;
using ProcureFlow.Business.Common;
using ProcureFlow.Business.Notifications;
using ProcureFlow.Business.Services;
using ProcureFlow.Entities.Enums;
using ProcureFlow.Entities.Requests;
using ProcureFlow.Tests.Infrastructure;

namespace ProcureFlow.Tests.Business;

/// <summary>Çok seviyeli onay (Sorumluluk Zinciri). Departman limiti varsayılan 50.000 ₺; BT bütçesi 100.000 ₺.</summary>
public class ApprovalChainTests
{
    private static async Task<PurchaseRequest> SubmitAsync(TestEnvironment env, decimal laptops)
    {
        var service = env.Get<PurchaseRequestService>();
        env.SignIn(env.ItStaff);
        var request = await service.CreateAsync(new PurchaseRequest
        {
            Title = "Bilgisayar",
            Items = { new PurchaseRequestItem { ProductId = env.Laptop.Id, Quantity = laptops } } // 30.000 ₺ / adet
        });
        await service.SubmitForApprovalAsync(request.Id);
        return request;
    }

    [Theory]
    [InlineData(30_000, 1)]
    [InlineData(50_000, 1)]
    [InlineData(50_001, 2)]
    [InlineData(1_000_000, 2)]
    public void GerekenSeviyeSayisi_TutaraGoreBelirlenir(decimal amount, int expectedLevels)
    {
        var chain = new ApprovalChain(new ApprovalPolicy());
        Assert.Equal(expectedLevels, chain.RequiredLevels(amount).Count);
    }

    [Fact]
    public async Task LimitAltindakiTalep_TekImzaylaOnaylanir()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var request = await SubmitAsync(env, 1);

        env.SignIn(env.ItManager);
        var decision = await env.Get<PurchaseRequestService>().ApproveAsync(request.Id);

        Assert.Equal(ApprovalOutcome.Completed, decision.Outcome);
        var saved = await env.Get<PurchaseRequestService>().GetDetailAsync(request.Id);
        Assert.Equal(RequestStatus.Onaylandi, saved.Status);
        Assert.Single(saved.Approvals);
    }

    [Fact]
    public async Task LimitiAsanTalep_DepartmanOnayindanSonraGenelMudureIletilir()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var request = await SubmitAsync(env, 2); // 60.000 ₺
        var service = env.Get<PurchaseRequestService>();

        env.SignIn(env.ItManager);
        var first = await service.ApproveAsync(request.Id);
        Assert.Equal(ApprovalOutcome.Forwarded, first.Outcome);
        Assert.Equal("Genel Müdür", first.NextLevel?.Name);

        var waiting = await service.GetDetailAsync(request.Id);
        Assert.Equal(RequestStatus.OnayBekliyor, waiting.Status);
        Assert.Equal(2, service.GetPendingLevel(waiting)?.Level);

        // Departman yöneticisi ikinci kez imzalayamaz.
        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => service.ApproveAsync(request.Id));
        Assert.Contains("Genel Müdür", ex.Message);

        env.SignIn(env.Admin);
        var second = await service.ApproveAsync(request.Id);
        Assert.Equal(ApprovalOutcome.Completed, second.Outcome);

        var approved = await service.GetDetailAsync(request.Id);
        Assert.Equal(RequestStatus.Onaylandi, approved.Status);
        Assert.Equal(new[] { 1, 2 }, approved.Approvals.OrderBy(a => a.Level).Select(a => a.Level));
        Assert.Equal(env.Admin.Id, approved.ApprovedById);
    }

    [Fact]
    public async Task GenelMudur_TumSeviyeleriTekIslemdeGecer()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var request = await SubmitAsync(env, 2);

        env.SignIn(env.Admin);
        var decision = await env.Get<PurchaseRequestService>().ApproveAsync(request.Id);

        Assert.Equal(ApprovalOutcome.Completed, decision.Outcome);
        Assert.Equal(2, decision.GrantedLevels.Count);
    }

    [Fact]
    public async Task Ret_ImzalariGecersizKilar_YenidenGonderimdeZincirBastanBaslar()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var request = await SubmitAsync(env, 2);
        var service = env.Get<PurchaseRequestService>();

        env.SignIn(env.ItManager);
        await service.ApproveAsync(request.Id);
        env.SignIn(env.Admin);
        await service.RejectAsync(request.Id, "Bu çeyrekte ertelendi");

        env.SignIn(env.ItStaff);
        await service.SubmitForApprovalAsync(request.Id);

        var resubmitted = await service.GetDetailAsync(request.Id);
        Assert.Empty(resubmitted.ActiveApprovals);
        Assert.Equal(1, service.GetPendingLevel(resubmitted)?.Level);
    }

    [Fact]
    public async Task GenelMudurOnayiBekleyenTalep_DepartmanYoneticisineDegilGenelMudureBildirilir()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var request = await SubmitAsync(env, 2);
        env.SignIn(env.ItManager);
        await env.Get<PurchaseRequestService>().ApproveAsync(request.Id);

        Assert.DoesNotContain(await env.Get<NotificationService>().GetAsync(), n => n.Title.Contains("onayınızı bekliyor"));

        env.SignIn(env.Admin);
        Assert.Contains(await env.Get<NotificationService>().GetAsync(), n => n.Title.Contains("Genel Müdür onayı"));
    }

    [Fact]
    public async Task EsikAyarlanabilir()
    {
        await using var env = await TestEnvironment.CreateAsync(s =>
            Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions.AddSingleton(s, new ApprovalPolicy { DepartmentManagerLimit = 10_000m }));
        var request = await SubmitAsync(env, 1); // 30.000 ₺ > 10.000 ₺

        env.SignIn(env.ItManager);
        var decision = await env.Get<PurchaseRequestService>().ApproveAsync(request.Id);
        Assert.Equal(ApprovalOutcome.Forwarded, decision.Outcome);
    }
}
