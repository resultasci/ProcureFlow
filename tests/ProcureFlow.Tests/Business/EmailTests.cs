using Microsoft.Extensions.DependencyInjection;
using ProcureFlow.Business.Email;
using ProcureFlow.Business.Services;
using ProcureFlow.Entities.Requests;
using ProcureFlow.Tests.Infrastructure;

namespace ProcureFlow.Tests.Business;

/// <summary>İş akışı e-postaları: kime, ne zaman gider; e-posta hatası akışı durdurmaz.</summary>
public class EmailTests
{
    private sealed class FakeSender : IEmailSender
    {
        public bool IsEnabled { get; set; } = true;
        public bool Fail { get; set; }
        public List<EmailMessage> Sent { get; } = [];
        public Task SendAsync(EmailMessage message)
        {
            if (Fail) throw new InvalidOperationException("SMTP kapalı");
            Sent.Add(message);
            return Task.CompletedTask;
        }
    }

    private static async Task<(TestEnvironment Env, FakeSender Mail, PurchaseRequest Request)> SetupAsync(decimal quantity)
    {
        var mail = new FakeSender();
        var env = await TestEnvironment.CreateAsync(s => s.AddSingleton<IEmailSender>(mail));
        env.SignIn(env.ItStaff);
        var request = await env.Get<PurchaseRequestService>().CreateAsync(new PurchaseRequest
        {
            Title = "Ekipman", Items = { new PurchaseRequestItem { ProductId = env.Laptop.Id, Quantity = quantity } }
        });
        return (env, mail, request);
    }

    [Fact]
    public async Task OnayaGonderim_DepartmanYoneticisine_OnaySonrasi_TalepSahibine()
    {
        var (env, mail, request) = await SetupAsync(1); // 30.000 TL: yalnızca departman yöneticisi
        await using var _ = env;
        var requests = env.Get<PurchaseRequestService>();

        await requests.SubmitForApprovalAsync(request.Id);
        var pending = Assert.Single(mail.Sent);
        Assert.Contains("itmanager@test.com", pending.To);
        Assert.DoesNotContain("hrmanager@test.com", pending.To); // başka departmanın yöneticisi değil
        Assert.DoesNotContain("itstaff@test.com", pending.To);

        env.SignIn(env.ItManager);
        await requests.ApproveAsync(request.Id);
        Assert.Equal(["itstaff@test.com"], mail.Sent[^1].To);
        Assert.Contains("onaylandı", mail.Sent[^1].Subject);
    }

    [Fact]
    public async Task UstSeviyeyeIletilen_GenelMudureGider_RetGerekcesiTalepSahibine()
    {
        var (env, mail, request) = await SetupAsync(2); // 60.000 TL: genel müdür onayı da gerekir
        await using var _ = env;
        var requests = env.Get<PurchaseRequestService>();
        await requests.SubmitForApprovalAsync(request.Id);

        env.SignIn(env.ItManager);
        await requests.ApproveAsync(request.Id);
        Assert.Equal(["admin@test.com"], mail.Sent[^1].To);

        env.SignIn(env.Admin);
        await requests.RejectAsync(request.Id, "Bütçe dönemi sonuna ertelendi");
        Assert.Equal(["itstaff@test.com"], mail.Sent[^1].To);
        Assert.Contains("Bütçe dönemi sonuna ertelendi", mail.Sent[^1].Body);
    }

    [Fact]
    public async Task EpostaHatasi_IsAkisiniDurdurmaz_KapaliysaGonderilmez()
    {
        var (env, mail, request) = await SetupAsync(1);
        await using var _ = env;
        mail.Fail = true;
        await env.Get<PurchaseRequestService>().SubmitForApprovalAsync(request.Id); // fırlatmamalı

        mail.Fail = false;
        mail.IsEnabled = false;
        env.SignIn(env.ItManager);
        await env.Get<PurchaseRequestService>().ApproveAsync(request.Id);
        Assert.Empty(mail.Sent);
    }

    [Fact]
    public void Ayarlar_EksikseKapali()
    {
        Assert.False(new EmailOptions { Enabled = true }.IsConfigured);
        Assert.False(new EmailOptions { Host = "smtp", FromAddress = "a@b.c" }.IsConfigured);
        Assert.True(new EmailOptions { Enabled = true, Host = "smtp", FromAddress = "a@b.c" }.IsConfigured);
    }
}
