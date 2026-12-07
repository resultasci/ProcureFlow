using Microsoft.EntityFrameworkCore;
using ProcureFlow.Business.Approvals;
using ProcureFlow.Business.Common;
using ProcureFlow.Business.Numbering;
using ProcureFlow.Business.Validation;
using ProcureFlow.DataAccess.Repositories;
using ProcureFlow.Entities.Catalog;
using ProcureFlow.Entities.Enums;
using ProcureFlow.Entities.Requests;

namespace ProcureFlow.Business.Services;

/// <summary>
/// Satın alma talebinin yaşam döngüsünü yönetir:
/// Taslak → Onay Bekliyor → Onaylandı / Reddedildi → Teklif → Sipariş → Tamamlandı.
/// </summary>
public class PurchaseRequestService
{
    /// <summary>İzin verilen durum geçişleri (basit bir durum makinesi).</summary>
    private static readonly Dictionary<RequestStatus, RequestStatus[]> AllowedTransitions = new()
    {
        [RequestStatus.Taslak] = new[] { RequestStatus.OnayBekliyor, RequestStatus.IptalEdildi },
        [RequestStatus.OnayBekliyor] = new[] { RequestStatus.Onaylandi, RequestStatus.Reddedildi, RequestStatus.IptalEdildi },
        [RequestStatus.Reddedildi] = new[] { RequestStatus.OnayBekliyor, RequestStatus.IptalEdildi },
        [RequestStatus.Onaylandi] = new[] { RequestStatus.TeklifAsamasinda, RequestStatus.IptalEdildi },
        [RequestStatus.TeklifAsamasinda] = new[] { RequestStatus.SiparisVerildi, RequestStatus.IptalEdildi },
        [RequestStatus.SiparisVerildi] = new[] { RequestStatus.Tamamlandi },
        [RequestStatus.Tamamlandi] = Array.Empty<RequestStatus>(),
        [RequestStatus.IptalEdildi] = Array.Empty<RequestStatus>()
    };

    private readonly IRepository<PurchaseRequest> _requests;
    private readonly IRepository<Product> _products;
    private readonly IDocumentNumberGenerator _numbers;
    private readonly BudgetService _budget;
    private readonly ApprovalChain _chain;
    private readonly UserSession _session;
    private readonly IDateTimeProvider _clock;
    private readonly Email.WorkflowMailer? _mailer;
    private readonly PurchaseRequestValidator _validator = new();

    public PurchaseRequestService(
        IRepository<PurchaseRequest> requests,
        IRepository<Product> products,
        IDocumentNumberGenerator numbers,
        BudgetService budget,
        ApprovalChain chain,
        UserSession session,
        IDateTimeProvider clock,
        Email.WorkflowMailer? mailer = null)
    {
        _mailer = mailer;
        _requests = requests;
        _products = products;
        _numbers = numbers;
        _budget = budget;
        _chain = chain;
        _session = session;
        _clock = clock;
    }

    public static bool CanTransition(RequestStatus from, RequestStatus to)
        => AllowedTransitions.TryGetValue(from, out var targets) && targets.Contains(to);

    /// <summary>Talepleri listeler. Yönetici ve satın alma uzmanı hepsini, diğerleri yalnızca kendi departmanınınkileri görür.</summary>
    public async Task<List<PurchaseRequest>> GetListAsync(RequestStatus? status = null)
    {
        var user = _session.RequireUser();
        var query = _requests.Query()
            .Include(r => r.Department)
            .Include(r => r.Requester)
            .Include(r => r.ApprovedBy)
            .Include(r => r.Items).ThenInclude(i => i.Product)
            .Include(r => r.Approvals).ThenInclude(a => a.Approver)
            .AsQueryable();

        if (!_session.IsInRole(UserRole.Yonetici, UserRole.SatinAlmaUzmani))
            query = query.Where(r => r.DepartmentId == user.DepartmentId);

        if (status is not null)
            query = query.Where(r => r.Status == status);

        return await query.OrderByDescending(r => r.RequestDate).ThenByDescending(r => r.Id).ToListAsync();
    }

    public async Task<PurchaseRequest> GetDetailAsync(int id)
        => await _requests.Table
               .Include(r => r.Department)
               .Include(r => r.Requester)
               .Include(r => r.ApprovedBy)
               .Include(r => r.Items).ThenInclude(i => i.Product).ThenInclude(p => p.Category)
               .Include(r => r.Approvals).ThenInclude(a => a.Approver)
               .FirstOrDefaultAsync(r => r.Id == id)
           ?? throw new EntityNotFoundException("Satın alma talebi", id);

    /// <summary>Oturumdaki kullanıcı adına yeni taslak talep oluşturur.</summary>
    public async Task<PurchaseRequest> CreateAsync(PurchaseRequest request)
    {
        var user = _session.RequireUser();

        request.RequesterId = user.Id;
        request.DepartmentId = user.DepartmentId;
        request.RequestDate = _clock.Today;
        request.Status = RequestStatus.Taslak;

        _validator.ValidateAndThrow(request);

        request.RequestNo = await _numbers.NextRequestNoAsync();
        await _requests.AddAsync(request);
        await _requests.SaveChangesAsync();
        return request;
    }

    /// <summary>Yalnızca taslak veya reddedilmiş talepler düzenlenebilir.</summary>
    public async Task UpdateAsync(PurchaseRequest changes)
    {
        var request = await GetDetailAsync(changes.Id);
        if (request.Status is not (RequestStatus.Taslak or RequestStatus.Reddedildi))
            throw new BusinessRuleException("Yalnızca taslak veya reddedilmiş talepler düzenlenebilir.");

        request.Title = changes.Title;
        request.Description = changes.Description;
        request.NeededByDate = changes.NeededByDate;
        _requests.ExpectVersion(request, changes.RowVersion);

        // Kalemleri yeniden oluştur: kaldırılanlar (yumuşak) silinir, kalanlar güncellenir.
        foreach (var removed in request.Items.Where(i => changes.Items.All(c => c.Id != i.Id)).ToList())
            request.Items.Remove(removed);

        foreach (var item in changes.Items)
        {
            var existing = request.Items.FirstOrDefault(i => i.Id == item.Id && item.Id != 0);
            if (existing is null)
                request.Items.Add(new PurchaseRequestItem { ProductId = item.ProductId, Quantity = item.Quantity, Note = item.Note });
            else
            {
                existing.ProductId = item.ProductId;
                existing.Quantity = item.Quantity;
                existing.Note = item.Note;
            }
        }

        _validator.ValidateAndThrow(request);
        await _requests.SaveChangesAsync();
    }

    public async Task SubmitForApprovalAsync(int id)
    {
        var request = await GetDetailAsync(id);
        EnsureOwnerOrManager(request);
        _validator.ValidateAndThrow(request);
        ChangeStatus(request, RequestStatus.OnayBekliyor);
        request.RejectionReason = null;
        VoidApprovals(request); // yeniden gönderilen talep zincire baştan girer
        await _requests.SaveChangesAsync();
        if (_mailer is not null) await _mailer.PendingApprovalAsync(request);
    }

    /// <summary>Talebin tutarına göre imzası gereken onay seviyeleri.</summary>
    public IReadOnlyList<ApprovalHandler> GetRequiredLevels(PurchaseRequest request)
        => _chain.RequiredLevels(request.EstimatedTotal);

    /// <summary>Onay bekleyen talepte sıradaki imza seviyesi.</summary>
    public ApprovalHandler? GetPendingLevel(PurchaseRequest request)
        => request.Status == RequestStatus.OnayBekliyor ? _chain.PendingLevel(request) : null;

    /// <summary>
    /// Oturumdaki kullanıcı adına onay verir. Onay zinciri (departman yöneticisi → genel müdür) tutara göre
    /// hangi seviyelerin imzalaması gerektiğine karar verir; son seviye de onaylayınca talep onaylanır.
    /// Departmanın kalan bütçesi her imzada kontrol edilir.
    /// </summary>
    public async Task<ApprovalDecision> ApproveAsync(int id)
    {
        var approver = _session.RequireUser();
        var request = await GetDetailAsync(id);

        if (request.Status != RequestStatus.OnayBekliyor)
            throw new BusinessRuleException("Yalnızca onay bekleyen talepler onaylanabilir.");

        var decision = _chain.Evaluate(request, approver);
        if (decision.Outcome == ApprovalOutcome.Denied)
            throw new BusinessRuleException(decision.Message);

        var budget = await _budget.GetStatusAsync(request.DepartmentId, request.RequestDate.Year);
        if (!budget.CanAfford(request.EstimatedTotal))
            throw new BusinessRuleException(
                $"Departman bütçesi yetersiz. Talep tutarı: {request.EstimatedTotal:N2} TL, kalan bütçe: {budget.Remaining:N2} TL.");

        var now = _clock.Now;
        foreach (var level in decision.GrantedLevels)
            request.Approvals.Add(new RequestApproval { Level = level.Level, LevelName = level.Name, ApproverId = approver.Id, ApprovedAt = now });

        if (decision.Outcome == ApprovalOutcome.Completed)
        {
            ChangeStatus(request, RequestStatus.Onaylandi);
            request.ApprovedById = approver.Id;
            request.ApprovedAt = now;
        }

        await _requests.SaveChangesAsync();
        if (_mailer is not null)
        {
            if (decision.Outcome == ApprovalOutcome.Completed) await _mailer.DecisionAsync(request, approved: true);
            else await _mailer.PendingApprovalAsync(request); // bir üst seviyeye iletildi
        }
        return decision;
    }

    /// <summary>Talebi reddeder. Yalnızca sıradaki onay seviyesinde imza yetkisi olan kişi reddedebilir.</summary>
    public async Task RejectAsync(int id, string reason)
    {
        var approver = _session.RequireUser();
        if (!approver.CanApproveRequests)
            throw new BusinessRuleException("Talep reddetme yetkiniz bulunmuyor.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new BusinessRuleException("Ret gerekçesi yazılmalıdır.");

        var request = await GetDetailAsync(id);
        var pending = GetPendingLevel(request);
        if (pending is not null && !pending.CanApprove(approver, request, out var denied) && approver.Role != UserRole.Yonetici)
            throw new BusinessRuleException(denied);

        ChangeStatus(request, RequestStatus.Reddedildi);
        VoidApprovals(request);
        request.RejectionReason = reason.Trim();
        request.ApprovedById = approver.Id;
        request.ApprovedAt = _clock.Now;
        await _requests.SaveChangesAsync();
        if (_mailer is not null) await _mailer.DecisionAsync(request, approved: false);
    }

    public async Task CancelAsync(int id)
    {
        var request = await GetDetailAsync(id);
        EnsureOwnerOrManager(request);
        ChangeStatus(request, RequestStatus.IptalEdildi);
        await _requests.SaveChangesAsync();
    }

    /// <summary>Kritik stok seviyesinin altındaki ürünler için otomatik taslak talep kalemleri önerir.</summary>
    public async Task<List<PurchaseRequestItem>> SuggestItemsForCriticalStockAsync()
    {
        var products = await _products.Query().Where(p => p.StockQuantity < p.MinimumStockLevel).ToListAsync();
        return products.Select(p => new PurchaseRequestItem
        {
            ProductId = p.Id,
            Product = p,
            // Minimum seviyenin iki katına tamamlayacak kadar öner.
            Quantity = p.MinimumStockLevel * 2 - p.StockQuantity,
            Note = "Kritik stok önerisi"
        }).ToList();
    }

    internal static void ChangeStatus(PurchaseRequest request, RequestStatus target)
    {
        if (!CanTransition(request.Status, target))
            throw new BusinessRuleException($"Talep '{request.Status}' durumundan '{target}' durumuna geçirilemez.");
        request.Status = target;
    }

    /// <summary>Ret ya da yeniden gönderimde önceki imzalar geçersiz sayılır (yumuşak silinir, geçmişte görünür).</summary>
    private static void VoidApprovals(PurchaseRequest request)
    {
        foreach (var approval in request.ActiveApprovals.ToList())
            approval.IsDeleted = true;
    }

    private void EnsureOwnerOrManager(PurchaseRequest request)
    {
        var user = _session.RequireUser();
        if (user.Id != request.RequesterId && !user.CanApproveRequests)
            throw new BusinessRuleException("Bu talep üzerinde işlem yapma yetkiniz yok.");
    }
}
