using ProcureFlow.Entities.Enums;
using ProcureFlow.Entities.Organization;
using ProcureFlow.Entities.Requests;

namespace ProcureFlow.Business.Approvals;

/// <summary>Onay eşikleri. Varsayılan: 50.000 ₺'ye kadar departman yöneticisi yeterli, üstü genel müdüre çıkar.</summary>
public sealed class ApprovalPolicy
{
    public decimal DepartmentManagerLimit { get; set; } = 50_000m;
}

/// <summary>Zincirin bir onay denemesine verdiği cevap.</summary>
public enum ApprovalOutcome
{
    /// <summary>Onaylayanın sıradaki seviyede yetkisi yok; hiçbir şey kaydedilmez.</summary>
    Denied,
    /// <summary>Onay kaydedildi, talep bir üst seviyenin onayını bekliyor.</summary>
    Forwarded,
    /// <summary>Gereken tüm seviyeler onayladı; talep onaylandı.</summary>
    Completed
}

public sealed record ApprovalDecision(
    ApprovalOutcome Outcome,
    IReadOnlyList<ApprovalHandler> GrantedLevels,
    ApprovalHandler? NextLevel,
    string Message);

/// <summary>Onay denemesi boyunca zincirde taşınan bilgi.</summary>
public sealed class ApprovalContext
{
    private readonly List<ApprovalHandler> _granted = new();

    public ApprovalContext(PurchaseRequest request, Employee approver)
    {
        Request = request;
        Approver = approver;
    }

    public PurchaseRequest Request { get; }
    public Employee Approver { get; }
    public decimal Amount => Request.EstimatedTotal;
    public IReadOnlyList<ApprovalHandler> Granted => _granted;

    public bool IsAlreadyApproved(int level) => Request.ActiveApprovals.Any(a => a.Level == level);
    internal void Grant(ApprovalHandler level) => _granted.Add(level);
}

/// <summary>
/// Sorumluluk Zinciri (Chain of Responsibility) halkası. Her seviye talebi ya kendi limiti içinde
/// sonuçlandırır ya da bir sonraki seviyeye devreder. Onaylayan bir üst seviyede de yetkiliyse
/// (ör. genel müdür) alt seviyeleri tek işlemde geçer.
/// </summary>
public abstract class ApprovalHandler
{
    private ApprovalHandler? _next;

    public abstract int Level { get; }
    public abstract string Name { get; }

    /// <summary>Bu seviyenin tek başına sonuçlandırabileceği en yüksek tutar; null ise sınırsız.</summary>
    public abstract decimal? Limit { get; }

    public ApprovalHandler? Next => _next;

    public ApprovalHandler SetNext(ApprovalHandler next)
    {
        _next = next;
        return next;
    }

    /// <summary>Onaylayan bu seviyede imza atabilir mi? Atamıyorsa nedenini döner.</summary>
    public abstract bool CanApprove(Employee approver, PurchaseRequest request, out string reason);

    public bool Covers(decimal amount) => Limit is null || amount <= Limit;

    public ApprovalDecision Handle(ApprovalContext context)
    {
        if (context.IsAlreadyApproved(Level))
            return PassOn(context);

        if (!CanApprove(context.Approver, context.Request, out var reason))
        {
            // Bu denemede hiç onay verilemediyse işlem reddedilir; en az bir seviye geçildiyse talep bu seviyede bekler.
            return context.Granted.Count == 0
                ? new ApprovalDecision(ApprovalOutcome.Denied, context.Granted, this, reason)
                : new ApprovalDecision(ApprovalOutcome.Forwarded, context.Granted, this,
                    $"Onayınız kaydedildi. Talep tutarı {context.Amount:N0} ₺ olduğu için {Name} onayına iletildi.");
        }

        context.Grant(this);
        return Covers(context.Amount) ? Complete(context) : PassOn(context);
    }

    private ApprovalDecision PassOn(ApprovalContext context)
        => _next?.Handle(context) ?? Complete(context);

    private static ApprovalDecision Complete(ApprovalContext context)
        => new(ApprovalOutcome.Completed, context.Granted, null, "Talep onaylandı.");
}

/// <summary>1. seviye: talebin kendi departmanının yöneticisi (genel müdür de yerine imza atabilir).</summary>
public sealed class DepartmentManagerApproval : ApprovalHandler
{
    private readonly ApprovalPolicy _policy;

    public DepartmentManagerApproval(ApprovalPolicy policy) => _policy = policy;

    public override int Level => 1;
    public override string Name => "Departman Yöneticisi";
    public override decimal? Limit => _policy.DepartmentManagerLimit;

    public override bool CanApprove(Employee approver, PurchaseRequest request, out string reason)
    {
        reason = string.Empty;
        if (!approver.CanApproveRequests)
            reason = "Talep onaylama yetkiniz bulunmuyor.";
        else if (approver.Role == UserRole.DepartmanYoneticisi && approver.DepartmentId != request.DepartmentId)
            reason = "Departman yöneticileri yalnızca kendi departmanlarının taleplerini onaylayabilir.";
        else if (approver.Id == request.RequesterId && approver.Role != UserRole.Yonetici)
            reason = "Kendi oluşturduğunuz talebi onaylayamazsınız.";
        return reason.Length == 0;
    }
}

/// <summary>2. seviye: departman limitini aşan talepler için genel müdür (Yönetici rolü).</summary>
public sealed class GeneralManagerApproval : ApprovalHandler
{
    public override int Level => 2;
    public override string Name => "Genel Müdür";
    public override decimal? Limit => null;

    public override bool CanApprove(Employee approver, PurchaseRequest request, out string reason)
    {
        reason = approver.Role == UserRole.Yonetici
            ? string.Empty
            : $"Bu talep {request.EstimatedTotal:N0} ₺ tutarında; departman limitini aştığı için {Name} onayı gerekiyor.";
        return reason.Length == 0;
    }
}

/// <summary>Onay zincirini kurar ve talep için gereken seviyeleri hesaplar.</summary>
public sealed class ApprovalChain
{
    public ApprovalChain(ApprovalPolicy policy)
    {
        Head = new DepartmentManagerApproval(policy);
        Head.SetNext(new GeneralManagerApproval());
    }

    public ApprovalHandler Head { get; }

    public ApprovalDecision Evaluate(PurchaseRequest request, Employee approver)
        => Head.Handle(new ApprovalContext(request, approver));

    /// <summary>Talep tutarı için imzası gereken seviyeler (sırasıyla).</summary>
    public IReadOnlyList<ApprovalHandler> RequiredLevels(decimal amount)
    {
        var result = new List<ApprovalHandler>();
        for (var handler = Head; handler is not null; handler = handler.Next)
        {
            result.Add(handler);
            if (handler.Covers(amount)) break;
        }
        return result;
    }

    /// <summary>Onay bekleyen talepte sıradaki imza seviyesi; hepsi tamamsa null.</summary>
    public ApprovalHandler? PendingLevel(PurchaseRequest request)
        => RequiredLevels(request.EstimatedTotal)
            .FirstOrDefault(h => !request.ActiveApprovals.Any(a => a.Level == h.Level));
}
