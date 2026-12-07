namespace ProcureFlow.DataAccess.Common;

/// <summary>Kaydedilmek istenen kayıt, okunduğundan beri başka bir kullanıcı tarafından değiştirilmiş ya da silinmiş.</summary>
public sealed class ConcurrencyConflictException : Exception
{
    public ConcurrencyConflictException(IReadOnlyList<string> entityNames, Exception inner)
        : base("Bu kayıt siz düzenlerken başka bir kullanıcı tarafından değiştirildi ya da silindi. " +
               "Ekran en güncel bilgilerle yenilendi; değişikliğinizi yeniden uygulayın.", inner)
    {
        EntityNames = entityNames;
    }

    public IReadOnlyList<string> EntityNames { get; }
}
