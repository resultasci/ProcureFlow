using ProcureFlow.Business.Common;

namespace ProcureFlow.Business.Ai;

/// <summary>Yapay zeka servisine ulaşılamadığında veya yanıt kullanılamadığında fırlatılır.</summary>
public class AiServiceException : BusinessRuleException
{
    public AiServiceException(string message) : base(message) { }
}

/// <summary>API anahtarı tanımlanmamışsa fırlatılır; kullanıcıya nasıl tanımlanacağını anlatır.</summary>
public sealed class AiNotConfiguredException : AiServiceException
{
    public AiNotConfiguredException() : base(
        "Yapay zeka özelliği için API anahtarı tanımlanmamış.\n\n" +
        "appsettings.json dosyasındaki \"Ai:ApiKey\" alanına Google Gemini API anahtarınızı yazın " +
        "veya PROCUREFLOW_Ai__ApiKey ortam değişkenini tanımlayın, ardından uygulamayı yeniden başlatın.")
    { }
}
