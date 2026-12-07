using System.Net;
using Microsoft.Extensions.DependencyInjection;
using ProcureFlow.Business.Ai;
using ProcureFlow.Business.Common;
using ProcureFlow.Business.Scoring;
using ProcureFlow.Business.Services;
using ProcureFlow.Entities.Catalog;
using ProcureFlow.Entities.Documents;
using ProcureFlow.Entities.Requests;
using ProcureFlow.Tests.Infrastructure;

namespace ProcureFlow.Tests.Business;

/// <summary>Yapay zeka katmanı: Gemini istemcisi (sahte HTTP ile), yanıt ayrıştırma ve istem (prompt) içerikleri.</summary>
public class AiAssistantTests
{
    // ------------------------------------------------------------ Gemini istemcisi

    private static GeminiTextGenerator Gemini(StubHttpHandler handler, string? key = "test-key")
        => new(new HttpClient(handler), new AiOptions { ApiKey = key, Model = "gemini-test" });

    private const string OkResponse = """
        {"candidates":[{"content":{"parts":[{"text":"iç düşünce","thought":true},{"text":"Merhaba "},{"text":"dünya"}]},"finishReason":"STOP"}]}
        """;

    [Fact]
    public async Task Gemini_AnahtariBasliktaGonderir_VeDusunceParcalariniAtlar()
    {
        var handler = new StubHttpHandler(HttpStatusCode.OK, OkResponse);

        var text = await Gemini(handler).GenerateAsync(new AiPrompt("sistem", "soru", JsonResponse: true));

        Assert.Equal("Merhaba dünya", text);
        Assert.Equal("test-key", handler.Request!.Headers.GetValues("x-goog-api-key").Single());
        Assert.DoesNotContain("test-key", handler.Request.RequestUri!.ToString());
        Assert.EndsWith("/models/gemini-test:generateContent", handler.Request.RequestUri.AbsolutePath);
        Assert.Contains("\"systemInstruction\"", handler.RequestBody);
        Assert.Contains("\"responseMimeType\":\"application/json\"", handler.RequestBody);
    }

    [Fact]
    public async Task Gemini_AnahtarYoksa_IstekGondermedenUyarir()
    {
        var handler = new StubHttpHandler(HttpStatusCode.OK, OkResponse);

        await Assert.ThrowsAsync<AiNotConfiguredException>(() => Gemini(handler, key: " ").GenerateAsync(new AiPrompt("s", "u")));
        Assert.Null(handler.Request);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "API anahtarı geçersiz")]
    [InlineData(HttpStatusCode.TooManyRequests, "kota")]
    [InlineData(HttpStatusCode.NotFound, "Model bulunamadı")]
    public async Task Gemini_HataKodlariniAnlasilirMesajaCevirir(HttpStatusCode status, string expected)
    {
        var handler = new StubHttpHandler(status, """{"error":{"code":0,"message":"ayrıntı"}}""");

        var ex = await Assert.ThrowsAsync<AiServiceException>(() => Gemini(handler).GenerateAsync(new AiPrompt("s", "u")));

        Assert.Contains(expected, ex.Message);
        Assert.Contains("ayrıntı", ex.Message);
    }

    [Fact]
    public void Gemini_EngellenenIstekte_NedeniBildirir()
    {
        var ex = Assert.Throws<AiServiceException>(() =>
            GeminiTextGenerator.ExtractText("""{"promptFeedback":{"blockReason":"SAFETY"}}"""));
        Assert.Contains("SAFETY", ex.Message);
    }

    // ------------------------------------------------------------ Talep taslağı ayrıştırma

    private static readonly Product[] Catalog =
    {
        new() { Id = 1, Code = "LPT", Name = "Laptop" },
        new() { Id = 2, Code = "MS", Name = "Mouse" }
    };

    [Fact]
    public void Taslak_KatalogdaOlmayanKodlariAyiklar_TekrarlariBirlestirir()
    {
        const string json = """
            ```json
            {"title":"Yeni ekip","items":[
              {"code":"lpt","quantity":2,"reason":"geliştirici"},
              {"code":"XYZ","quantity":1,"reason":"uydurma"},
              {"code":"LPT","quantity":1,"reason":"yedek"},
              {"code":"MS","quantity":0,"reason":"sıfır"}],
             "note":"Sandalye katalogda yok"}
            ```
            """;

        var draft = AiAssistantService.ParseDraft(json, Catalog);

        var item = Assert.Single(draft.Items);
        Assert.Equal("LPT", item.Product.Code);
        Assert.Equal(3, item.Quantity);
        Assert.Equal(new[] { "XYZ" }, draft.UnknownCodes);
        Assert.Equal("Yeni ekip", draft.Title);
        Assert.Equal("Sandalye katalogda yok", draft.Note);
    }

    [Fact]
    public void Taslak_GecersizJson_AnlasilirHataVerir()
        => Assert.Throws<AiServiceException>(() => AiAssistantService.ParseDraft("bu json değil", Catalog));

    // ------------------------------------------------------------ Servis istemleri (sahte sağlayıcı)

    private static async Task<(TestEnvironment Env, FakeAiTextGenerator Ai)> CreateAsync()
    {
        var fake = new FakeAiTextGenerator();
        var env = await TestEnvironment.CreateAsync(s => s.AddSingleton<IAiTextGenerator>(fake));
        return (env, fake);
    }

    [Fact]
    public async Task TeklifYorumu_TeklifVerileriniGonderir_KisiselVeriGondermez()
    {
        var (env, ai) = await CreateAsync();
        await using var _ = env;

        env.SignIn(env.ItStaff);
        var requests = env.Get<PurchaseRequestService>();
        var request = await requests.CreateAsync(new PurchaseRequest
        {
            Title = "Ekip donanımı",
            Items = { new PurchaseRequestItem { ProductId = env.Laptop.Id, Quantity = 2 } }
        });
        await requests.SubmitForApprovalAsync(request.Id);
        env.SignIn(env.ItManager);
        await requests.ApproveAsync(request.Id);
        if ((await requests.GetDetailAsync(request.Id)).Status != ProcureFlow.Entities.Enums.RequestStatus.Onaylandi)
        {
            env.SignIn(env.Admin); // limit aşıldıysa genel müdür onayı
            await requests.ApproveAsync(request.Id);
        }
        env.SignIn(env.Buyer);

        var quotations = env.Get<QuotationService>();
        foreach (var (supplier, price, days) in new[] { (env.SupplierA, 29_000m, 3), (env.SupplierB, 27_000m, 20) })
            await quotations.CreateAsync(new Quotation
            {
                PurchaseRequestId = request.Id, SupplierId = supplier.Id, DocumentDate = env.Clock.Today,
                ValidUntil = env.Clock.Today.AddDays(10), DeliveryDays = days,
                Items = { new QuotationItem { ProductId = env.Laptop.Id, Quantity = 2, UnitPrice = price, VatRate = 20 } }
            });

        var result = await env.Get<AiAssistantService>().ExplainQuotationComparisonAsync(request.Id, new WeightedScoringStrategy());

        Assert.Equal(ai.Response, result);
        var prompt = ai.LastPrompt!.UserText;
        Assert.Contains("Alfa", prompt);
        Assert.Contains("Beta", prompt);
        Assert.Contains("[EN UCUZ]", prompt);
        Assert.Contains("[SİSTEM ÖNERİSİ]", prompt);
        Assert.Contains("fiyat %60", prompt);
        // Personel adı, kullanıcı adı ve e-posta modele gönderilmez.
        Assert.DoesNotContain("itstaff", prompt);
        Assert.DoesNotContain("@test.com", prompt);
    }

    [Fact]
    public async Task TeklifYorumu_TeklifYoksa_ModeliCagirmaz()
    {
        var (env, ai) = await CreateAsync();
        await using var _ = env;
        env.SignIn(env.ItStaff);
        var request = await env.Get<PurchaseRequestService>().CreateAsync(new PurchaseRequest
        {
            Title = "Boş", Items = { new PurchaseRequestItem { ProductId = env.Mouse.Id, Quantity = 1 } }
        });

        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            env.Get<AiAssistantService>().ExplainQuotationComparisonAsync(request.Id, new WeightedScoringStrategy()));
        Assert.Null(ai.LastPrompt);
    }

    [Fact]
    public async Task TalepTaslagi_KataloguGonderir_VeDogrulanmisUrunleriDondurur()
    {
        var (env, ai) = await CreateAsync();
        await using var _ = env;
        env.SignIn(env.ItStaff);
        ai.Response = """{"title":"Stajyer ekipmanı","items":[{"code":"MS","quantity":3,"reason":"3 stajyer"}],"note":""}""";

        var draft = await env.Get<AiAssistantService>().DraftRequestFromTextAsync("3 stajyer için fare lazım, haftaya başlıyorlar");

        Assert.True(ai.LastPrompt!.JsonResponse);
        Assert.Contains("LPT | Laptop", ai.LastPrompt.UserText);
        Assert.Equal(env.Mouse.Id, Assert.Single(draft.Items).Product.Id);
        Assert.Null(draft.Note);
    }

    [Fact]
    public async Task TalepTaslagi_CokKisaMetin_DogrulamaHatasi()
    {
        var (env, ai) = await CreateAsync();
        await using var _ = env;
        env.SignIn(env.ItStaff);

        await Assert.ThrowsAsync<ValidationException>(() => env.Get<AiAssistantService>().DraftRequestFromTextAsync("laptop"));
        Assert.Null(ai.LastPrompt);
    }

    [Fact]
    public async Task TedarikciAnalizi_VeYoneticiOzeti_VeriIcerenIstemGonderir()
    {
        var (env, ai) = await CreateAsync();
        await using var _ = env;
        env.SignIn(env.Admin);
        var assistant = env.Get<AiAssistantService>();

        await assistant.AnalyzeSupplierAsync(env.SupplierA.Id);
        Assert.Contains("Tedarikçi: Alfa", ai.LastPrompt!.UserText);
        Assert.Contains("4,5/5", ai.LastPrompt.UserText);

        await assistant.SummarizeDashboardAsync();
        Assert.Contains("Bilgi Teknolojileri", ai.LastPrompt!.UserText);
        Assert.Contains("Laptop: stok 1, minimum 2", ai.LastPrompt.UserText);
    }

    [Fact]
    public async Task YapayZeka_OturumAcilmadanKullanilamaz()
    {
        var (env, _) = await CreateAsync();
        await using var __ = env;
        await Assert.ThrowsAnyAsync<Exception>(() => env.Get<AiAssistantService>().SummarizeDashboardAsync());
    }
}
