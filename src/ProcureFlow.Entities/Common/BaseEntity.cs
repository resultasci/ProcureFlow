namespace ProcureFlow.Entities.Common;

/// <summary>
/// Tüm varlıkların ortak atası. Kimlik, denetim (audit) ve yumuşak silme bilgilerini taşır.
/// Soyut olduğu için doğrudan örneklenemez.
/// </summary>
public abstract class BaseEntity : IAuditable, ISoftDeletable
{
    public int Id { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public bool IsDeleted { get; set; }
}
