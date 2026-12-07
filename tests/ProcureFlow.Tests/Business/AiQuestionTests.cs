using Microsoft.Extensions.DependencyInjection;
using ProcureFlow.Business.Ai;
using ProcureFlow.Business.Common;
using ProcureFlow.Business.Services;
using ProcureFlow.Entities.Requests;
using ProcureFlow.Tests.Infrastructure;

namespace ProcureFlow.Tests.Business;

/// <summary>Doğal dille soru-cevap: model yalnızca izinli sorguları seçebilir, veri yetkiye göre süzülür.</summary>
public class AiQuestionTests
{
    /// <summary>Sırayla hazır yanıt veren sahte model; gönderilen istemleri kaydeder.</summary>
    private sealed class ScriptedAi : IAiTextGenerator
    {
        public Queue<string> Responses { get; } = new();
        public List<AiPrompt> Prompts { get; } = [];
        public string ProviderName => "Sahte";
        public bool IsConfigured => true;
        public Task<string> GenerateAsync(AiPrompt prompt, CancellationToken cancellationToken = default)
        {
            Prompts.Add(prompt);
            return Task.FromResult(Responses.Dequeue());
        }
    }

    private static async Task<(TestEnvironment, ScriptedAi)> CreateAsync()
    {
        var ai = new ScriptedAi();
        return (await TestEnvironment.CreateAsync(s => s.AddSingleton<IAiTextGenerator>(ai)), ai);
    }

    [Fact]
    public async Task Soru_SecilenSorguVerisiyleCevaplanir_KisiAdiGonderilmez()
    {
        var (env, ai) = await CreateAsync();
        await using var _ = env;
        env.SignIn(env.ItStaff);
        var request = await env.Get<PurchaseRequestService>().CreateAsync(new PurchaseRequest
        {
            Title = "Toplantı odası ekranı", Items = { new PurchaseRequestItem { ProductId = env.Laptop.Id, Quantity = 1 } }
        });
        await env.Get<PurchaseRequestService>().SubmitForApprovalAsync(request.Id);

        env.SignIn(env.ItManager);
        ai.Responses.Enqueue("""{"queries": ["bekleyen_talepler", "uydurma_sorgu"]}""");
        ai.Responses.Enqueue("Onayınızı bekleyen **1** talep var.");
        var answer = await env.Get<AiQuestionService>().AskAsync("Onayımı bekleyen talepler hangileri?");

        Assert.Equal("Onayınızı bekleyen **1** talep var.", answer.Answer);
        Assert.Single(answer.UsedData); // listede olmayan anahtar yok sayıldı
        var dataPrompt = ai.Prompts[1].UserText;
        Assert.Contains("Toplantı odası ekranı", dataPrompt);
        Assert.Contains("30.000,00 ₺", dataPrompt);
        Assert.DoesNotContain("itstaff", dataPrompt); // talep sahibinin adı gönderilmez
        Assert.True(ai.Prompts[0].JsonResponse);
    }

    [Fact]
    public async Task Personel_SatinAlmaVerisiSecemez_YetkisizAnahtarYokSayilir()
    {
        var (env, ai) = await CreateAsync();
        await using var _ = env;
        env.SignIn(env.ItStaff);
        var service = env.Get<AiQuestionService>();
        Assert.DoesNotContain(service.AvailableQueries, q => q.Key == "odenmemis_faturalar");
        await Assert.ThrowsAsync<BusinessRuleException>(() => service.RunAsync("odenmemis_faturalar"));

        ai.Responses.Enqueue("""{"queries": ["odenmemis_faturalar"]}""");
        var answer = await service.AskAsync("Ödenmemiş faturalar ne kadar?");
        Assert.Empty(answer.UsedData);
        Assert.Contains("cevaplayamıyorum", answer.Answer);
        Assert.Single(ai.Prompts); // veri adımına hiç geçilmedi
        Assert.DoesNotContain("odenmemis_faturalar", ai.Prompts[0].UserText); // katalogda bile gösterilmedi
    }

    [Fact]
    public async Task Personel_YalnizcaKendiTaleplerininDurumunuGorur()
    {
        var (env, _) = await CreateAsync();
        await using var __ = env;
        var requests = env.Get<PurchaseRequestService>();
        env.SignIn(env.ItManager);
        await requests.CreateAsync(new PurchaseRequest { Title = "Yöneticinin talebi", Items = { new PurchaseRequestItem { ProductId = env.Mouse.Id, Quantity = 1 } } });
        env.SignIn(env.ItStaff);
        await requests.CreateAsync(new PurchaseRequest { Title = "Benim talebim", Items = { new PurchaseRequestItem { ProductId = env.Mouse.Id, Quantity = 2 } } });

        var text = await env.Get<AiQuestionService>().RunAsync("talep_durumlari");
        Assert.Contains("Taslak: 1 talep, 1.000,00 ₺", text);
    }

    [Fact]
    public async Task BozukJson_AnlasilirHata()
    {
        var (env, ai) = await CreateAsync();
        await using var _ = env;
        env.SignIn(env.Buyer);
        ai.Responses.Enqueue("SELECT * FROM Invoices");
        await Assert.ThrowsAsync<AiServiceException>(() => env.Get<AiQuestionService>().AskAsync("Faturalar?"));
    }
}
