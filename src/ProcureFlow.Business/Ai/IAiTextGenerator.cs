namespace ProcureFlow.Business.Ai;

/// <summary>Yapay zeka modeline gönderilen istek.</summary>
/// <param name="SystemInstruction">Modelin rolünü ve kurallarını belirleyen talimat.</param>
/// <param name="UserText">Analiz edilecek veriler ve soru.</param>
/// <param name="JsonResponse">true ise model yanıtı JSON olarak üretir.</param>
/// <param name="Temperature">0 = tutarlı/deterministik, 1 = yaratıcı.</param>
public sealed record AiPrompt(string SystemInstruction, string UserText, bool JsonResponse = false, double Temperature = 0.4);

/// <summary>
/// Metin üreten yapay zeka sağlayıcısı soyutlaması. İş katmanı sağlayıcıdan bağımsızdır;
/// Gemini yerine başka bir model eklemek için yalnızca yeni bir uygulama (implementation) yazmak yeterlidir.
/// Testlerde sahte (fake) bir uygulama kullanılır.
/// </summary>
public interface IAiTextGenerator
{
    string ProviderName { get; }
    bool IsConfigured { get; }
    Task<string> GenerateAsync(AiPrompt prompt, CancellationToken cancellationToken = default);
}
