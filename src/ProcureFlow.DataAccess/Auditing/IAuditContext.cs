namespace ProcureFlow.DataAccess.Auditing;

/// <summary>Denetim kaydına yazılacak kullanıcı ve zaman bilgisi (iş katmanı oturumdan sağlar).</summary>
public interface IAuditContext
{
    int? UserId { get; }
    string UserName { get; }
    DateTime Now { get; }
}
