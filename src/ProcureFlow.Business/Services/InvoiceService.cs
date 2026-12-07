using Microsoft.EntityFrameworkCore;
using ProcureFlow.Business.Common;
using ProcureFlow.Business.Numbering;
using ProcureFlow.DataAccess.Repositories;
using ProcureFlow.Entities.Documents;
using ProcureFlow.Entities.Enums;

namespace ProcureFlow.Business.Services;

public class InvoiceService
{
    private readonly IRepository<Invoice> _invoices;
    private readonly IRepository<PurchaseOrder> _orders;
    private readonly IDocumentNumberGenerator _numbers;
    private readonly UserSession _session;
    private readonly IDateTimeProvider _clock;

    public InvoiceService(
        IRepository<Invoice> invoices,
        IRepository<PurchaseOrder> orders,
        IDocumentNumberGenerator numbers,
        UserSession session,
        IDateTimeProvider clock)
    {
        _invoices = invoices;
        _orders = orders;
        _numbers = numbers;
        _session = session;
        _clock = clock;
    }

    public Task<List<Invoice>> GetListAsync(bool onlyUnpaid = false)
    {
        var query = _invoices.Query()
            .Include(i => i.Supplier)
            .Include(i => i.PurchaseOrder)
            .Include(i => i.Items).ThenInclude(x => x.Product)
            .AsQueryable();

        if (onlyUnpaid)
            query = query.Where(i => i.Status == InvoiceStatus.Odenmedi || i.Status == InvoiceStatus.KismenOdendi);

        return query.OrderBy(i => i.DueDate).ToListAsync();
    }

    /// <summary>Teslim alınan sipariş kalemlerinden fatura oluşturur.</summary>
    public async Task<Invoice> CreateFromOrderAsync(int orderId, int paymentTermDays = 30, string? notes = null)
    {
        _session.RequireRole(UserRole.SatinAlmaUzmani, UserRole.Yonetici);

        if (paymentTermDays is < 0 or > 365)
            throw new BusinessRuleException("Vade 0 ile 365 gün arasında olmalıdır.");

        var order = await _orders.Table
                        .Include(o => o.Items)
                        .Include(o => o.Invoices)
                        .FirstOrDefaultAsync(o => o.Id == orderId)
                    ?? throw new EntityNotFoundException("Sipariş", orderId);

        if (order.Status is not (OrderStatus.KismenTeslimAlindi or OrderStatus.TeslimAlindi))
            throw new BusinessRuleException("Fatura yalnızca teslim alınmış siparişler için oluşturulabilir.");

        if (order.Invoices.Any(i => i.Status != InvoiceStatus.Iptal))
            throw new BusinessRuleException("Bu sipariş için zaten bir fatura kayıtlı.");

        var invoice = new Invoice
        {
            DocumentNo = await _numbers.NextDocumentNoAsync<Invoice, InvoiceItem>(),
            DocumentDate = _clock.Today,
            DueDate = _clock.Today.AddDays(paymentTermDays),
            SupplierId = order.SupplierId,
            PurchaseOrderId = order.Id,
            Notes = notes,
            Status = InvoiceStatus.Odenmedi
        };

        foreach (var item in order.Items.Where(i => i.ReceivedQuantity > 0))
        {
            invoice.Items.Add(new InvoiceItem
            {
                ProductId = item.ProductId,
                Quantity = item.ReceivedQuantity,
                UnitPrice = item.UnitPrice,
                VatRate = item.VatRate
            });
        }

        await _invoices.AddAsync(invoice);
        await _invoices.SaveChangesAsync();
        return invoice;
    }

    /// <summary>Faturaya ödeme işler; tamamı ödenince durum "Ödendi" olur.</summary>
    public async Task RegisterPaymentAsync(int invoiceId, decimal amount)
    {
        _session.RequireRole(UserRole.SatinAlmaUzmani, UserRole.Yonetici);

        var invoice = await _invoices.Table.Include(i => i.Items).FirstOrDefaultAsync(i => i.Id == invoiceId)
                      ?? throw new EntityNotFoundException("Fatura", invoiceId);

        if (invoice.Status is InvoiceStatus.Odendi or InvoiceStatus.Iptal)
            throw new BusinessRuleException("Bu faturaya ödeme yapılamaz.");
        if (amount <= 0)
            throw new BusinessRuleException("Ödeme tutarı sıfırdan büyük olmalıdır.");
        if (amount > invoice.RemainingAmount)
            throw new BusinessRuleException($"Ödeme tutarı kalan borçtan ({invoice.RemainingAmount:N2} TL) fazla olamaz.");

        invoice.PaidAmount += amount;
        invoice.Status = invoice.RemainingAmount == 0 ? InvoiceStatus.Odendi : InvoiceStatus.KismenOdendi;
        await _invoices.SaveChangesAsync();
    }

    public async Task<List<Invoice>> GetOverdueAsync()
    {
        var today = _clock.Today;
        var unpaid = await GetListAsync(onlyUnpaid: true);
        return unpaid.Where(i => i.IsOverdue(today)).ToList();
    }
}
