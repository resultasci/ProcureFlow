using ProcureFlow.Business.Common;
using ProcureFlow.DataAccess.Auditing;

namespace ProcureFlow.Business.Auditing;

/// <summary>Denetim kaydına oturumdaki kullanıcıyı ve uygulama saatini verir.</summary>
public sealed class SessionAuditContext : IAuditContext
{
    private readonly UserSession _session;
    private readonly IDateTimeProvider _clock;

    public SessionAuditContext(UserSession session, IDateTimeProvider clock)
    {
        _session = session;
        _clock = clock;
    }

    public int? UserId => _session.CurrentUser?.Id;
    public string UserName => _session.CurrentUser?.FullName ?? "Sistem";
    public DateTime Now => _clock.Now;
}
