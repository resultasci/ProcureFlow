using ProcureFlow.Business.Common;

namespace ProcureFlow.Business.Notifications;

/// <summary>
/// Kayıtlı tüm bildirim kaynaklarını oturumdaki kullanıcı için çalıştırır ve sonuçları
/// önem derecesine, ardından tarihe göre sıralı tek bir liste olarak döner.
/// </summary>
public class NotificationService
{
    private readonly IEnumerable<INotificationSource> _sources;
    private readonly UserSession _session;

    public NotificationService(IEnumerable<INotificationSource> sources, UserSession session)
    {
        _sources = sources;
        _session = session;
    }

    public async Task<IReadOnlyList<Notification>> GetAsync(CancellationToken cancellationToken = default)
    {
        var user = _session.RequireUser();
        var result = new List<Notification>();
        foreach (var source in _sources.Where(s => s.AppliesTo(user)))
            result.AddRange(await source.GetAsync(user, cancellationToken));

        return result
            .OrderByDescending(n => n.Severity)
            .ThenBy(n => n.Date ?? DateTime.MaxValue)
            .ToList();
    }
}
