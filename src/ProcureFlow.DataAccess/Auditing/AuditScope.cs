namespace ProcureFlow.DataAccess.Auditing;

/// <summary>Toplu işlemlerde (demo veri yükleme gibi) denetim kaydını geçici olarak kapatır.</summary>
public static class AuditScope
{
    private static readonly AsyncLocal<bool> Suppressed = new();

    public static bool IsSuppressed => Suppressed.Value;

    public static IDisposable Suppress()
    {
        var previous = Suppressed.Value;
        Suppressed.Value = true;
        return new Restore(previous);
    }

    private sealed class Restore : IDisposable
    {
        private readonly bool _previous;
        public Restore(bool previous) => _previous = previous;
        public void Dispose() => Suppressed.Value = _previous;
    }
}
