using ProcureFlow.Entities.Common;
using ProcureFlow.Entities.Organization;

namespace ProcureFlow.Entities.Documents;

/// <summary>
/// Bir belgeye (talep, teklif, sipariş, fatura) eklenen dosya: tedarikçi teklif PDF'i, fatura taraması, irsaliye vb.
/// İçerik veritabanında tutulur; böylece yedeklemeye dahildir ve paylaşılan klasöre ihtiyaç duyulmaz.
/// </summary>
public class DocumentAttachment : BaseEntity
{
    public const long MaxSizeBytes = 10 * 1024 * 1024;

    /// <summary>Bağlı olduğu kaydın türü (ör. "PurchaseRequest") ve kimliği.</summary>
    public string EntityType { get; set; } = string.Empty;
    public int EntityId { get; set; }

    public string FileName { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public byte[] Content { get; set; } = [];
    public string? Note { get; set; }

    public int UploadedById { get; set; }
    public Employee UploadedBy { get; set; } = null!;
}
