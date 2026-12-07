namespace ProcureFlow.Business.Ai;

/// <summary>
/// Yapay zeka sağlayıcısı ayarları. API anahtarı kaynak koda veya git'e eklenmez;
/// appsettings.json (git dışı) ya da PROCUREFLOW_Ai__ApiKey ortam değişkeninden okunur.
/// </summary>
public sealed class AiOptions
{
    public string Provider { get; set; } = "Gemini";
    public string Model { get; set; } = "gemini-2.5-flash";
    public string? ApiKey { get; set; }
    public string Endpoint { get; set; } = "https://generativelanguage.googleapis.com/v1beta";
    public int TimeoutSeconds { get; set; } = 60;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey);
}
