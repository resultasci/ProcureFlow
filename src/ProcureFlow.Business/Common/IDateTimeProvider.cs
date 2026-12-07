namespace ProcureFlow.Business.Common;

/// <summary>Tarihe bağlı iş kurallarının test edilebilmesi için sistem saatini soyutlar.</summary>
public interface IDateTimeProvider
{
    DateTime Now { get; }
    DateTime Today { get; }
}

public sealed class SystemDateTimeProvider : IDateTimeProvider
{
    public DateTime Now => DateTime.Now;
    public DateTime Today => DateTime.Today;
}
