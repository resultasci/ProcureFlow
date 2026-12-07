using ProcureFlow.Business.Common;
using ProcureFlow.Business.Services;
using ProcureFlow.Entities.Enums;
using ProcureFlow.Entities.Requests;
using ProcureFlow.Tests.Infrastructure;

namespace ProcureFlow.Tests.Business;

public class PurchaseRequestWorkflowTests
{
    private static PurchaseRequest NewRequest(TestEnvironment env, decimal laptopQty = 1) => new()
    {
        Title = "Bilgisayar ihtiyacı",
        Items = { new PurchaseRequestItem { ProductId = env.Laptop.Id, Quantity = laptopQty } }
    };

    [Fact]
    public async Task YeniTalep_TaslakOlarakNumaralanipKaydedilir()
    {
        await using var env = await TestEnvironment.CreateAsync();
        env.SignIn(env.ItStaff);

        var request = await env.Get<PurchaseRequestService>().CreateAsync(NewRequest(env));

        Assert.Equal("TLP-2026-0001", request.RequestNo);
        Assert.Equal(RequestStatus.Taslak, request.Status);
        Assert.Equal(env.It.Id, request.DepartmentId);
    }

    [Fact]
    public async Task KalemsizTalep_DogrulamaHatasiVerir()
    {
        await using var env = await TestEnvironment.CreateAsync();
        env.SignIn(env.ItStaff);

        var ex = await Assert.ThrowsAsync<ValidationException>(() =>
            env.Get<PurchaseRequestService>().CreateAsync(new PurchaseRequest { Title = "Boş" }));
        Assert.Contains(ex.Errors, e => e.Contains("en az bir"));
    }

    [Fact]
    public async Task DepartmanYoneticisi_TalebiOnaylayabilir()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var service = env.Get<PurchaseRequestService>();
        env.SignIn(env.ItStaff);
        var request = await service.CreateAsync(NewRequest(env));
        await service.SubmitForApprovalAsync(request.Id);

        env.SignIn(env.ItManager);
        await service.ApproveAsync(request.Id);

        var saved = await service.GetDetailAsync(request.Id);
        Assert.Equal(RequestStatus.Onaylandi, saved.Status);
        Assert.Equal(env.ItManager.Id, saved.ApprovedById);
    }

    [Fact]
    public async Task Personel_TalepOnaylayamaz()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var service = env.Get<PurchaseRequestService>();
        env.SignIn(env.ItStaff);
        var request = await service.CreateAsync(NewRequest(env));
        await service.SubmitForApprovalAsync(request.Id);

        await Assert.ThrowsAsync<BusinessRuleException>(() => service.ApproveAsync(request.Id));
    }

    [Fact]
    public async Task BaskaDepartmaninYoneticisi_TalebiOnaylayamaz()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var service = env.Get<PurchaseRequestService>();
        env.SignIn(env.ItStaff);
        var request = await service.CreateAsync(NewRequest(env));
        await service.SubmitForApprovalAsync(request.Id);

        env.SignIn(env.HrManager);
        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => service.ApproveAsync(request.Id));
        Assert.Contains("kendi departman", ex.Message);
    }

    [Fact]
    public async Task ButceyiAsanTalep_Onaylanamaz()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var service = env.Get<PurchaseRequestService>();
        env.SignIn(env.ItStaff);
        // 4 x 30.000 = 120.000 TL > 100.000 TL bütçe
        var request = await service.CreateAsync(NewRequest(env, laptopQty: 4));
        await service.SubmitForApprovalAsync(request.Id);

        env.SignIn(env.ItManager);
        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => service.ApproveAsync(request.Id));
        Assert.Contains("bütçe", ex.Message);
    }

    [Fact]
    public async Task OnaylananTalepler_KalanButcedenDusulur()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var service = env.Get<PurchaseRequestService>();

        for (var i = 0; i < 3; i++)
        {
            env.SignIn(env.ItStaff);
            var r = await service.CreateAsync(NewRequest(env));
            await service.SubmitForApprovalAsync(r.Id);
            env.SignIn(env.ItManager);
            await service.ApproveAsync(r.Id);
        }

        var status = await env.Get<BudgetService>().GetStatusAsync(env.It.Id);
        Assert.Equal(90_000m, status.Committed);
        Assert.Equal(10_000m, status.Remaining);
        Assert.Equal(90m, status.UsagePercent);
    }

    [Fact]
    public async Task Ret_GerekceZorunludur()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var service = env.Get<PurchaseRequestService>();
        env.SignIn(env.ItStaff);
        var request = await service.CreateAsync(NewRequest(env));
        await service.SubmitForApprovalAsync(request.Id);

        env.SignIn(env.ItManager);
        await Assert.ThrowsAsync<BusinessRuleException>(() => service.RejectAsync(request.Id, "  "));

        await service.RejectAsync(request.Id, "Bütçe planında yok");
        Assert.Equal(RequestStatus.Reddedildi, (await service.GetDetailAsync(request.Id)).Status);
    }

    [Theory]
    [InlineData(RequestStatus.Taslak, RequestStatus.Onaylandi, false)]
    [InlineData(RequestStatus.Taslak, RequestStatus.OnayBekliyor, true)]
    [InlineData(RequestStatus.Reddedildi, RequestStatus.OnayBekliyor, true)]
    [InlineData(RequestStatus.Tamamlandi, RequestStatus.IptalEdildi, false)]
    [InlineData(RequestStatus.SiparisVerildi, RequestStatus.Tamamlandi, true)]
    public void DurumGecisleri_KurallaraUyar(RequestStatus from, RequestStatus to, bool expected)
        => Assert.Equal(expected, PurchaseRequestService.CanTransition(from, to));
}
