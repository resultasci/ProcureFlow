using ProcureFlow.Entities.Common;
using ProcureFlow.Entities.Enums;

namespace ProcureFlow.Entities.Organization;

/// <summary>Sisteme giriş yapan personel. <see cref="Person"/> sınıfından kalıtım alır.</summary>
public class Employee : Person
{
    public string Username { get; set; } = string.Empty;

    /// <summary>Parola asla düz metin saklanmaz; yalnızca tuzlanmış özeti (hash) tutulur.</summary>
    public string PasswordHash { get; set; } = string.Empty;

    public UserRole Role { get; set; } = UserRole.Personel;
    public bool IsActive { get; set; } = true;

    /// <summary>Yönetici parolayı sıfırladıysa kullanıcı ilk girişte yeni parola belirlemek zorundadır.</summary>
    public bool MustChangePassword { get; set; }

    public int DepartmentId { get; set; }
    public Department Department { get; set; } = null!;

    /// <summary>Satın alma talebini onaylayabilir mi?</summary>
    public bool CanApproveRequests => Role is UserRole.DepartmanYoneticisi or UserRole.Yonetici;
}
