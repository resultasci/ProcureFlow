using ProcureFlow.Business.Common;
using ProcureFlow.Business.Services;
using ProcureFlow.Entities.Documents;
using ProcureFlow.Entities.Enums;
using ProcureFlow.Entities.Requests;
using ProcureFlow.Tests.Infrastructure;

namespace ProcureFlow.Tests.Business;

/// <summary>Talep → teklif → sipariş → mal kabul → fatura → ödeme akışının uçtan uca testleri.</summary>
public class ProcurementFlowTests
{
    private static async Task<PurchaseRequest> ApprovedRequestAsync(TestEnvironment env)
    {
        var service = env.Get<PurchaseRequestService>();
        env.SignIn(env.ItStaff);
        var request = await service.CreateAsync(new PurchaseRequest
        {
            Title = "Ekip donanımı",
            Items =
            {
                new PurchaseRequestItem { ProductId = env.Laptop.Id, Quantity = 2 },
                new PurchaseRequestItem { ProductId = env.Mouse.Id, Quantity = 4 }
            }
        });
        await service.SubmitForApprovalAsync(request.Id);
        env.SignIn(env.ItManager);
        await service.ApproveAsync(request.Id);          // 1. seviye: departman yöneticisi
        env.SignIn(env.Admin);
        await service.ApproveAsync(request.Id);          // 62.000 ₺ > 50.000 ₺: genel müdür onayı
        env.SignIn(env.Buyer);
        return request;
    }

    private static Quotation NewQuotation(TestEnvironment env, int requestId, int supplierId, decimal laptopPrice, int deliveryDays, decimal discount = 0)
        => new()
        {
            PurchaseRequestId = requestId,
            SupplierId = supplierId,
            DocumentDate = env.Clock.Today,
            ValidUntil = env.Clock.Today.AddDays(10),
            DeliveryDays = deliveryDays,
            Items =
            {
                new QuotationItem { ProductId = env.Laptop.Id, Quantity = 2, UnitPrice = laptopPrice, VatRate = 20, SupplierDiscountRate = discount },
                new QuotationItem { ProductId = env.Mouse.Id, Quantity = 4, UnitPrice = 400, VatRate = 20 }
            }
        };

    [Fact]
    public async Task OnaylanmamisTalebe_TeklifGirilemez()
    {
        await using var env = await TestEnvironment.CreateAsync();
        env.SignIn(env.ItStaff);
        var draft = await env.Get<PurchaseRequestService>().CreateAsync(new PurchaseRequest
        {
            Title = "Taslak",
            Items = { new PurchaseRequestItem { ProductId = env.Mouse.Id, Quantity = 1 } }
        });

        env.SignIn(env.Buyer);
        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            env.Get<QuotationService>().CreateAsync(NewQuotation(env, draft.Id, env.SupplierA.Id, 28_000, 5)));
    }

    [Fact]
    public async Task TeklifKabulu_SiparisOlusturur_DigerTeklifleriReddeder()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var request = await ApprovedRequestAsync(env);
        var quotations = env.Get<QuotationService>();

        var a = await quotations.CreateAsync(NewQuotation(env, request.Id, env.SupplierA.Id, 28_000, 5, discount: 10));
        var b = await quotations.CreateAsync(NewQuotation(env, request.Id, env.SupplierB.Id, 27_000, 15));

        var order = await quotations.AcceptAsync(a.Id);

        Assert.StartsWith("SIP-2026-", order.DocumentNo);
        Assert.Equal(env.SupplierA.Id, order.SupplierId);
        // %10 iskonto siparişe net birim fiyat olarak aktarılır: 28.000 → 25.200
        Assert.Equal(25_200m, order.Items.Single(i => i.ProductId == env.Laptop.Id).UnitPrice);

        var all = await quotations.GetByRequestAsync(request.Id);
        Assert.Equal(QuotationStatus.KabulEdildi, all.Single(q => q.Id == a.Id).Status);
        Assert.Equal(QuotationStatus.Reddedildi, all.Single(q => q.Id == b.Id).Status);

        var savedRequest = await env.Get<PurchaseRequestService>().GetDetailAsync(request.Id);
        Assert.Equal(RequestStatus.SiparisVerildi, savedRequest.Status);
    }

    [Fact]
    public async Task AyniTedarikcidenIkinciAktifTeklif_Engellenir()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var request = await ApprovedRequestAsync(env);
        var quotations = env.Get<QuotationService>();

        await quotations.CreateAsync(NewQuotation(env, request.Id, env.SupplierA.Id, 28_000, 5));
        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            quotations.CreateAsync(NewQuotation(env, request.Id, env.SupplierA.Id, 26_000, 5)));
    }

    [Fact]
    public async Task Karsilastirma_SuresiDolanTeklifleriDisarida_Birakir()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var request = await ApprovedRequestAsync(env);
        var quotations = env.Get<QuotationService>();

        await quotations.CreateAsync(NewQuotation(env, request.Id, env.SupplierA.Id, 28_000, 5));
        await quotations.CreateAsync(NewQuotation(env, request.Id, env.SupplierB.Id, 27_000, 15));

        Assert.Equal(2, (await quotations.CompareAsync(request.Id)).Count);

        env.Clock.Now = env.Clock.Now.AddDays(30);
        Assert.Empty(await quotations.CompareAsync(request.Id));
    }

    [Fact]
    public async Task MalKabul_StokArtirir_TamTeslimdeTalebiTamamlar()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var request = await ApprovedRequestAsync(env);
        var quotations = env.Get<QuotationService>();
        var orders = env.Get<PurchaseOrderService>();

        var q = await quotations.CreateAsync(NewQuotation(env, request.Id, env.SupplierA.Id, 28_000, 5));
        var order = await quotations.AcceptAsync(q.Id);

        // Gönderilmemiş siparişe mal kabulü yapılamaz.
        var laptopLine = order.Items.Single(i => i.ProductId == env.Laptop.Id);
        var mouseLine = order.Items.Single(i => i.ProductId == env.Mouse.Id);
        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            orders.ReceiveGoodsAsync(order.Id, new Dictionary<int, decimal> { [laptopLine.Id] = 1 }));

        await orders.MarkAsSentAsync(order.Id);

        // Kısmi teslimat
        await orders.ReceiveGoodsAsync(order.Id, new Dictionary<int, decimal> { [laptopLine.Id] = 1 });
        Assert.Equal(OrderStatus.KismenTeslimAlindi, (await orders.GetDetailAsync(order.Id)).Status);
        Assert.Equal(2m, env.Laptop.StockQuantity);

        // Fazla teslimat reddedilir
        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            orders.ReceiveGoodsAsync(order.Id, new Dictionary<int, decimal> { [laptopLine.Id] = 5 }));

        // Kalan teslimat
        await orders.ReceiveGoodsAsync(order.Id, new Dictionary<int, decimal> { [laptopLine.Id] = 1, [mouseLine.Id] = 4 });

        Assert.Equal(OrderStatus.TeslimAlindi, (await orders.GetDetailAsync(order.Id)).Status);
        Assert.Equal(14m, env.Mouse.StockQuantity);
        Assert.Equal(RequestStatus.Tamamlandi, (await env.Get<PurchaseRequestService>().GetDetailAsync(request.Id)).Status);
    }

    [Fact]
    public async Task Fatura_TeslimAlinanMiktarlardanOlusur_OdemeyleKapanir()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var request = await ApprovedRequestAsync(env);
        var quotations = env.Get<QuotationService>();
        var orders = env.Get<PurchaseOrderService>();
        var invoices = env.Get<InvoiceService>();

        var q = await quotations.CreateAsync(NewQuotation(env, request.Id, env.SupplierA.Id, 28_000, 5));
        var order = await quotations.AcceptAsync(q.Id);
        await orders.MarkAsSentAsync(order.Id);

        // Teslimat olmadan fatura kesilemez.
        await Assert.ThrowsAsync<BusinessRuleException>(() => invoices.CreateFromOrderAsync(order.Id));

        var laptopLine = order.Items.Single(i => i.ProductId == env.Laptop.Id);
        await orders.ReceiveGoodsAsync(order.Id, new Dictionary<int, decimal> { [laptopLine.Id] = 2 });

        var invoice = await invoices.CreateFromOrderAsync(order.Id, paymentTermDays: 30);
        // Yalnızca teslim alınan 2 laptop faturalanır: 2 x 28.000 + %20 KDV = 67.200
        Assert.Equal(67_200m, invoice.GrandTotal);
        Assert.Equal(env.Clock.Today.AddDays(30), invoice.DueDate);

        // Aynı sipariş için ikinci fatura engellenir.
        await Assert.ThrowsAsync<BusinessRuleException>(() => invoices.CreateFromOrderAsync(order.Id));

        // Kalandan fazla ödeme yapılamaz.
        await Assert.ThrowsAsync<BusinessRuleException>(() => invoices.RegisterPaymentAsync(invoice.Id, 70_000m));

        await invoices.RegisterPaymentAsync(invoice.Id, 20_000m);
        Assert.Equal(InvoiceStatus.KismenOdendi, invoice.Status);

        await invoices.RegisterPaymentAsync(invoice.Id, 47_200m);
        Assert.Equal(InvoiceStatus.Odendi, invoice.Status);
        Assert.Equal(0m, invoice.RemainingAmount);
    }

    [Fact]
    public async Task VadesiGecenFaturalar_Listelenir()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var request = await ApprovedRequestAsync(env);
        var quotations = env.Get<QuotationService>();
        var orders = env.Get<PurchaseOrderService>();
        var invoices = env.Get<InvoiceService>();

        var q = await quotations.CreateAsync(NewQuotation(env, request.Id, env.SupplierA.Id, 28_000, 5));
        var order = await quotations.AcceptAsync(q.Id);
        await orders.MarkAsSentAsync(order.Id);
        await orders.ReceiveGoodsAsync(order.Id, order.Items.ToDictionary(i => i.Id, i => i.Quantity));
        await invoices.CreateFromOrderAsync(order.Id, paymentTermDays: 10);

        Assert.Empty(await invoices.GetOverdueAsync());
        env.Clock.Now = env.Clock.Now.AddDays(11);
        Assert.Single(await invoices.GetOverdueAsync());
    }
}
