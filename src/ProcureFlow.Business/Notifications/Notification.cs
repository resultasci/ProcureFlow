using ProcureFlow.Entities.Organization;

namespace ProcureFlow.Business.Notifications;

public enum NotificationSeverity
{
    Info = 0,
    Warning = 1,
    Critical = 2
}

/// <summary>Bildirime tıklanınca açılacak ekran.</summary>
public enum NotificationTarget
{
    PurchaseRequests,
    Quotations,
    PurchaseOrders,
    Invoices,
    Products,
    Budgets,
    Suppliers
}

/// <summary>Kullanıcının dikkat etmesi gereken tek bir durum (onay bekleyen talep, vadesi geçen fatura...).</summary>
public sealed record Notification(
    string Title,
    string Detail,
    NotificationSeverity Severity,
    NotificationTarget Target,
    int? EntityId = null,
    DateTime? Date = null);

/// <summary>
/// Bildirim üreten tek bir kural. Her kaynak yalnızca kendi konusuna bakar ve hangi kullanıcıları
/// ilgilendirdiğine kendisi karar verir; yeni bir uyarı türü eklemek için yeni bir sınıf yazmak yeterlidir.
/// </summary>
public interface INotificationSource
{
    bool AppliesTo(Employee user);

    Task<IReadOnlyList<Notification>> GetAsync(Employee user, CancellationToken cancellationToken = default);
}
