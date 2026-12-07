namespace ProcureFlow.Entities.Auditing;

public enum AuditAction
{
    Eklendi = 0,
    Guncellendi = 1,
    Silindi = 2
}

/// <summary>
/// Bir kayıtta yapılan değişikliğin izi: kim, ne zaman, hangi kayıtta, hangi alanı neden neye çevirdi.
/// Kendisi denetlenmez ve silinmez; bu yüzden <c>BaseEntity</c>'den türemez.
/// </summary>
public class AuditLog
{
    public long Id { get; set; }
    public DateTime Timestamp { get; set; }

    public int? UserId { get; set; }
    public string UserName { get; set; } = string.Empty;

    public AuditAction Action { get; set; }

    /// <summary>Varlık sınıfının adı (ör. PurchaseRequest).</summary>
    public string EntityType { get; set; } = string.Empty;
    public int EntityId { get; set; }

    /// <summary>Kaydın okunur adı (talep no, ürün kodu, firma adı...).</summary>
    public string? EntityLabel { get; set; }

    /// <summary>Kalem ve imza gibi alt kayıtlarda bağlı olduğu belge (zaman çizelgesinde birlikte gösterilir).</summary>
    public string? ParentType { get; set; }
    public int? ParentId { get; set; }

    /// <summary>Değişen alanlar, her satırda "Alan: eski → yeni".</summary>
    public string? Changes { get; set; }
}
