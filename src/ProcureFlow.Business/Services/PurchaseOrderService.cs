using Microsoft.EntityFrameworkCore;
using ProcureFlow.Business.Common;
using ProcureFlow.DataAccess.Repositories;
using ProcureFlow.Entities.Documents;
using ProcureFlow.Entities.Enums;

namespace ProcureFlow.Business.Services;

public class PurchaseOrderService
{
    private readonly IRepository<PurchaseOrder> _orders;
    private readonly UserSession _session;
    private readonly IDateTimeProvider _clock;

    public PurchaseOrderService(IRepository<PurchaseOrder> orders, UserSession session, IDateTimeProvider clock)
    {
        _orders = orders;
        _session = session;
        _clock = clock;
    }

    public Task<List<PurchaseOrder>> GetListAsync(OrderStatus? status = null)
    {
        var query = _orders.Query()
            .Include(o => o.Supplier)
            .Include(o => o.Items).ThenInclude(i => i.Product)
            .AsQueryable();

        if (status is not null)
            query = query.Where(o => o.Status == status);

        return query.OrderByDescending(o => o.DocumentDate).ThenByDescending(o => o.Id).ToListAsync();
    }

    public async Task<PurchaseOrder> GetDetailAsync(int id)
        => await _orders.Table
               .Include(o => o.Supplier)
               .Include(o => o.PurchaseRequest)
               .Include(o => o.Quotation)
               .Include(o => o.Invoices)
               .Include(o => o.Items).ThenInclude(i => i.Product)
               .FirstOrDefaultAsync(o => o.Id == id)
           ?? throw new EntityNotFoundException("Sipariş", id);

    public async Task MarkAsSentAsync(int id)
    {
        _session.RequireRole(UserRole.SatinAlmaUzmani, UserRole.Yonetici);
        var order = await GetDetailAsync(id);
        if (order.Status != OrderStatus.Olusturuldu)
            throw new BusinessRuleException("Yalnızca yeni oluşturulmuş siparişler tedarikçiye gönderilebilir.");
        order.Status = OrderStatus.TedarikciyeGonderildi;
        await _orders.SaveChangesAsync();
    }

    /// <summary>
    /// Mal kabul: teslim alınan miktarları işler, ürün stoklarını artırır ve sipariş durumunu günceller.
    /// Sipariş tamamen teslim alınırsa bağlı talep "Tamamlandı" olur.
    /// </summary>
    /// <param name="receivedQuantities">Sipariş kalemi Id → bu teslimatta gelen miktar.</param>
    public async Task ReceiveGoodsAsync(int orderId, IReadOnlyDictionary<int, decimal> receivedQuantities)
    {
        _session.RequireUser();
        var order = await GetDetailAsync(orderId);

        if (order.Status is not (OrderStatus.TedarikciyeGonderildi or OrderStatus.KismenTeslimAlindi))
            throw new BusinessRuleException("Mal kabulü yalnızca tedarikçiye gönderilmiş siparişler için yapılabilir.");

        if (receivedQuantities.Count == 0 || receivedQuantities.All(kv => kv.Value == 0))
            throw new BusinessRuleException("Teslim alınan en az bir kalem girilmelidir.");

        foreach (var (itemId, quantity) in receivedQuantities)
        {
            if (quantity == 0) continue;

            var item = order.Items.FirstOrDefault(i => i.Id == itemId)
                       ?? throw new BusinessRuleException($"Kalem bu siparişe ait değil (Id: {itemId}).");

            if (quantity < 0)
                throw new BusinessRuleException("Teslim miktarı negatif olamaz.");
            if (quantity > item.RemainingQuantity)
                throw new BusinessRuleException(
                    $"{item.Product.Name} için en fazla {item.RemainingQuantity:N2} teslim alınabilir.");

            item.ReceivedQuantity += quantity;
            item.Product.StockQuantity += quantity;
        }

        order.Status = order.IsFullyReceived ? OrderStatus.TeslimAlindi : OrderStatus.KismenTeslimAlindi;
        if (order.IsFullyReceived)
            order.DeliveredAt = _clock.Now;

        if (order.IsFullyReceived && order.PurchaseRequest is { } request && request.Status == RequestStatus.SiparisVerildi)
            PurchaseRequestService.ChangeStatus(request, RequestStatus.Tamamlandi);

        await _orders.SaveChangesAsync();
    }

    public async Task CancelAsync(int id)
    {
        _session.RequireRole(UserRole.SatinAlmaUzmani, UserRole.Yonetici);
        var order = await GetDetailAsync(id);
        if (order.Items.Any(i => i.ReceivedQuantity > 0))
            throw new BusinessRuleException("Teslimat alınmış sipariş iptal edilemez.");
        if (order.Status == OrderStatus.IptalEdildi)
            throw new BusinessRuleException("Sipariş zaten iptal edilmiş.");
        order.Status = OrderStatus.IptalEdildi;
        await _orders.SaveChangesAsync();
    }
}
