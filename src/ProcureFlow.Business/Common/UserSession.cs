using ProcureFlow.Entities.Enums;
using ProcureFlow.Entities.Organization;

namespace ProcureFlow.Business.Common;

/// <summary>Uygulamaya giriş yapmış kullanıcının oturum bilgisi.</summary>
public class UserSession
{
    public Employee? CurrentUser { get; private set; }

    public bool IsAuthenticated => CurrentUser is not null;

    public void SignIn(Employee employee) => CurrentUser = employee ?? throw new ArgumentNullException(nameof(employee));

    public void SignOut() => CurrentUser = null;

    /// <summary>Oturum açık değilse hata verir, açıksa kullanıcıyı döner.</summary>
    public Employee RequireUser()
        => CurrentUser ?? throw new BusinessRuleException("Bu işlem için oturum açmanız gerekir.");

    public bool IsInRole(params UserRole[] roles) => CurrentUser is not null && roles.Contains(CurrentUser.Role);

    public void RequireRole(params UserRole[] roles)
    {
        if (!IsInRole(roles))
            throw new BusinessRuleException("Bu işlem için yetkiniz bulunmuyor.");
    }
}
