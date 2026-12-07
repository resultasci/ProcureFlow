namespace ProcureFlow.Business.Common;

/// <summary>Bir iş kuralı ihlal edildiğinde fırlatılır (ör. bütçe aşımı, geçersiz durum geçişi).</summary>
public class BusinessRuleException : Exception
{
    public BusinessRuleException(string message) : base(message) { }
}
