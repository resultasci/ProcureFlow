using Microsoft.EntityFrameworkCore;
using ProcureFlow.Business.Common;
using ProcureFlow.Business.Numbering;
using ProcureFlow.Business.Scoring;
using ProcureFlow.Business.Validation;
using ProcureFlow.DataAccess.Repositories;
using ProcureFlow.Entities.Documents;
using ProcureFlow.Entities.Enums;
using ProcureFlow.Entities.Requests;
using ProcureFlow.Entities.Suppliers;

namespace ProcureFlow.Business.Services;

public class QuotationService
{
    private readonly IRepository<Quotation> _quotations;
    private readonly IRepository<PurchaseRequest> _requests;
    private readonly IRepository<Supplier> _suppliers;
    private readonly IRepository<PurchaseOrder> _orders;
    private readonly IDocumentNumberGenerator _numbers;
    private readonly UserSession _session;
    private readonly IDateTimeProvider _clock;
    private readonly QuotationValidator _validator = new();

    public QuotationService(
        IRepository<Quotation> quotations,
        IRepository<PurchaseRequest> requests,
        IRepository<Supplier> suppliers,
        IRepository<PurchaseOrder> orders,
        IDocumentNumberGenerator numbers,
        UserSession session,
        IDateTimeProvider clock)
    {
        _quotations = quotations;
        _requests = requests;
        _suppliers = suppliers;
        _orders = orders;
        _numbers = numbers;
        _session = session;
        _clock = clock;
    }

    public Task<List<Quotation>> GetByRequestAsync(int purchaseRequestId)
        => _quotations.Query()
            .Include(q => q.Supplier)
            .Include(q => q.Items).ThenInclude(i => i.Product)
            .Where(q => q.PurchaseRequestId == purchaseRequestId)
            .OrderBy(q => q.DocumentDate)
            .ToListAsync();

    /// <summary>Onaylanmış bir talep için tedarikçi teklifini kaydeder.</summary>
    public async Task<Quotation> CreateAsync(Quotation quotation)
    {
        _session.RequireRole(UserRole.SatinAlmaUzmani, UserRole.Yonetici);

        var request = await _requests.Table.FirstOrDefaultAsync(r => r.Id == quotation.PurchaseRequestId)
                      ?? throw new EntityNotFoundException("Satın alma talebi", quotation.PurchaseRequestId);

        if (request.Status is not (RequestStatus.Onaylandi or RequestStatus.TeklifAsamasinda))
            throw new BusinessRuleException("Yalnızca onaylanmış talepler için teklif girilebilir.");

        var supplier = await _suppliers.GetByIdAsync(quotation.SupplierId)
                       ?? throw new EntityNotFoundException("Tedarikçi", quotation.SupplierId);
        if (!supplier.IsActive)
            throw new BusinessRuleException("Pasif tedarikçiden teklif girilemez.");

        if (await _quotations.AnyAsync(q => q.PurchaseRequestId == request.Id && q.SupplierId == supplier.Id
                                             && q.Status != QuotationStatus.Reddedildi))
            throw new BusinessRuleException("Bu tedarikçinin bu talep için zaten aktif bir teklifi var.");

        _validator.ValidateAndThrow(quotation);

        quotation.DocumentNo = await _numbers.NextDocumentNoAsync<Quotation, QuotationItem>();
        quotation.Status = QuotationStatus.Beklemede;

        if (request.Status == RequestStatus.Onaylandi)
            PurchaseRequestService.ChangeStatus(request, RequestStatus.TeklifAsamasinda);

        await _quotations.AddAsync(quotation);
        await _quotations.SaveChangesAsync();
        return quotation;
    }

    /// <summary>Talebe gelen teklifleri seçilen stratejiye göre puanlayıp sıralar.</summary>
    public async Task<IReadOnlyList<QuotationComparison>> CompareAsync(int purchaseRequestId, IQuotationScoringStrategy? strategy = null)
    {
        var today = _clock.Today;
        var candidates = (await GetByRequestAsync(purchaseRequestId))
            .Where(q => q.Status == QuotationStatus.Beklemede && !q.IsExpired(today))
            .ToList();

        return (strategy ?? new WeightedScoringStrategy()).Score(candidates);
    }

    /// <summary>
    /// Teklifi kabul eder: diğer teklifler reddedilir, teklif kalemlerinden sipariş oluşturulur
    /// ve talep "Sipariş Verildi" durumuna geçer. Hepsi tek kayıt işleminde yapılır.
    /// </summary>
    public async Task<PurchaseOrder> AcceptAsync(int quotationId)
    {
        _session.RequireRole(UserRole.SatinAlmaUzmani, UserRole.Yonetici);

        var quotation = await _quotations.Table
                            .Include(q => q.Items)
                            .Include(q => q.PurchaseRequest)
                            .FirstOrDefaultAsync(q => q.Id == quotationId)
                        ?? throw new EntityNotFoundException("Teklif", quotationId);

        if (quotation.Status != QuotationStatus.Beklemede)
            throw new BusinessRuleException("Yalnızca beklemedeki teklifler kabul edilebilir.");

        if (quotation.IsExpired(_clock.Today))
        {
            quotation.Status = QuotationStatus.SuresiDoldu;
            await _quotations.SaveChangesAsync();
            throw new BusinessRuleException("Teklifin geçerlilik süresi dolmuş.");
        }

        var others = await _quotations.Table
            .Where(q => q.PurchaseRequestId == quotation.PurchaseRequestId && q.Id != quotation.Id && q.Status == QuotationStatus.Beklemede)
            .ToListAsync();
        foreach (var other in others)
            other.Status = QuotationStatus.Reddedildi;

        quotation.Status = QuotationStatus.KabulEdildi;
        PurchaseRequestService.ChangeStatus(quotation.PurchaseRequest, RequestStatus.SiparisVerildi);

        var order = new PurchaseOrder
        {
            DocumentNo = await _numbers.NextDocumentNoAsync<PurchaseOrder, PurchaseOrderItem>(),
            DocumentDate = _clock.Today,
            SupplierId = quotation.SupplierId,
            PurchaseRequestId = quotation.PurchaseRequestId,
            QuotationId = quotation.Id,
            ExpectedDeliveryDate = _clock.Today.AddDays(quotation.DeliveryDays),
            Status = OrderStatus.Olusturuldu,
            Notes = $"{quotation.DocumentNo} numaralı tekliften oluşturuldu."
        };

        // Siparişte iskonto satırı yoktur; iskontolu net birim fiyat siparişe aktarılır.
        foreach (var item in quotation.Items)
        {
            order.Items.Add(new PurchaseOrderItem
            {
                ProductId = item.ProductId,
                Quantity = item.Quantity,
                UnitPrice = Math.Round(item.UnitPrice * (1 - item.DiscountRate / 100m), 2),
                VatRate = item.VatRate
            });
        }

        await _orders.AddAsync(order);
        await _quotations.SaveChangesAsync();
        return order;
    }

    public async Task RejectAsync(int quotationId)
    {
        _session.RequireRole(UserRole.SatinAlmaUzmani, UserRole.Yonetici);
        var quotation = await _quotations.GetByIdAsync(quotationId) ?? throw new EntityNotFoundException("Teklif", quotationId);
        if (quotation.Status != QuotationStatus.Beklemede)
            throw new BusinessRuleException("Yalnızca beklemedeki teklifler reddedilebilir.");
        quotation.Status = QuotationStatus.Reddedildi;
        await _quotations.SaveChangesAsync();
    }
}
