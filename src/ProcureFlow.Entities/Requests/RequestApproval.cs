using ProcureFlow.Entities.Common;
using ProcureFlow.Entities.Organization;

namespace ProcureFlow.Entities.Requests;

/// <summary>Çok seviyeli onay zincirinde bir seviyenin verdiği onay.</summary>
public class RequestApproval : BaseEntity
{
    public int PurchaseRequestId { get; set; }
    public PurchaseRequest PurchaseRequest { get; set; } = null!;

    /// <summary>Zincirdeki sıra (1 = departman yöneticisi, 2 = genel müdür).</summary>
    public int Level { get; set; }
    public string LevelName { get; set; } = string.Empty;

    public int ApproverId { get; set; }
    public Employee Approver { get; set; } = null!;
    public DateTime ApprovedAt { get; set; }
}
