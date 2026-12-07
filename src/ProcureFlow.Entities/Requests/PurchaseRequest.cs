using ProcureFlow.Entities.Common;
using ProcureFlow.Entities.Enums;
using ProcureFlow.Entities.Organization;

namespace ProcureFlow.Entities.Requests;

/// <summary>Bir departmanın ihtiyaç bildirdiği satın alma talebi.</summary>
public class PurchaseRequest : BaseEntity
{
    public string RequestNo { get; set; } = string.Empty;
    public DateTime RequestDate { get; set; } = DateTime.Today;
    public DateTime? NeededByDate { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public RequestStatus Status { get; set; } = RequestStatus.Taslak;

    public int RequesterId { get; set; }
    public Employee Requester { get; set; } = null!;

    public int DepartmentId { get; set; }
    public Department Department { get; set; } = null!;

    public int? ApprovedById { get; set; }
    public Employee? ApprovedBy { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public string? RejectionReason { get; set; }

    public ICollection<PurchaseRequestItem> Items { get; set; } = new List<PurchaseRequestItem>();

    /// <summary>Onay zincirinde şimdiye kadar verilmiş onaylar.</summary>
    public ICollection<RequestApproval> Approvals { get; set; } = new List<RequestApproval>();

    /// <summary>Ret ya da yeniden gönderimle geçersiz sayılmamış imzalar.</summary>
    public IEnumerable<RequestApproval> ActiveApprovals => Approvals.Where(a => !a.IsDeleted);

    /// <summary>Tahmini fiyatlarla hesaplanan talep tutarı.</summary>
    public decimal EstimatedTotal => Items.Sum(i => i.EstimatedLineTotal);
}
