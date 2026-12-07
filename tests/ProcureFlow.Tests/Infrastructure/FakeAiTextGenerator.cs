using ProcureFlow.Business.Ai;

namespace ProcureFlow.Tests.Infrastructure;

/// <summary>Gerçek API çağırmadan sabit yanıt döndüren ve gönderilen istemi kaydeden sahte sağlayıcı.</summary>
public sealed class FakeAiTextGenerator : IAiTextGenerator
{
    public string Response { get; set; } = "## Öneri\n- Test yanıtı";
    public AiPrompt? LastPrompt { get; private set; }

    public string ProviderName => "Sahte AI";
    public bool IsConfigured => true;

    public Task<string> GenerateAsync(AiPrompt prompt, CancellationToken cancellationToken = default)
    {
        LastPrompt = prompt;
        return Task.FromResult(Response);
    }
}

/// <summary>HttpClient isteklerini yakalayıp hazır yanıt döndüren işleyici.</summary>
public sealed class StubHttpHandler : HttpMessageHandler
{
    private readonly HttpResponseMessage _response;
    public HttpRequestMessage? Request { get; private set; }
    public string? RequestBody { get; private set; }

    public StubHttpHandler(System.Net.HttpStatusCode status, string body)
        => _response = new HttpResponseMessage(status) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Request = request;
        RequestBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        return _response;
    }
}
