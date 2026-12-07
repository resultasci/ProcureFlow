using ProcureFlow.Entities.Documents;

namespace ProcureFlow.Tests.Entities;

public class DocumentCalculationTests
{
    [Fact]
    public void LineItem_KdvVeIndirimliTutariDogruHesaplar()
    {
        var item = new QuotationItem { Quantity = 10, UnitPrice = 100m, VatRate = 20m, SupplierDiscountRate = 10m };

        Assert.Equal(1000m, item.GrossAmount);
        Assert.Equal(100m, item.DiscountAmount);
        Assert.Equal(900m, item.NetAmount);
        Assert.Equal(180m, item.VatAmount);
        Assert.Equal(1080m, item.LineTotal);
    }

    [Fact]
    public void SiparisSatiri_IndirimUygulamaz()
    {
        LineItem item = new PurchaseOrderItem { Quantity = 2, UnitPrice = 50m, VatRate = 10m };

        Assert.Equal(0m, item.DiscountRate);
        Assert.Equal(110m, item.LineTotal);
    }

    [Fact]
    public void BelgeToplamlari_SatirlarinToplaminaEsittir()
    {
        var invoice = new Invoice
        {
            Items =
            {
                new InvoiceItem { Quantity = 1, UnitPrice = 100m, VatRate = 20m },
                new InvoiceItem { Quantity = 3, UnitPrice = 10m, VatRate = 10m }
            },
            PaidAmount = 50m
        };

        Assert.Equal(130m, invoice.SubTotal);
        Assert.Equal(23m, invoice.VatTotal);
        Assert.Equal(153m, invoice.GrandTotal);
        Assert.Equal(103m, invoice.RemainingAmount);
    }

    [Fact]
    public void BelgeOnekleri_CokBicimlilikIleBelirlenir()
    {
        Assert.Equal("TKL", new Quotation().DocumentPrefix);
        Assert.Equal("SIP", new PurchaseOrder().DocumentPrefix);
        Assert.Equal("FTR", new Invoice().DocumentPrefix);
    }

    [Fact]
    public void Siparis_TumSatirlarTeslimAlinincaTamamlanmisSayilir()
    {
        var order = new PurchaseOrder
        {
            Items =
            {
                new PurchaseOrderItem { Quantity = 5, ReceivedQuantity = 5 },
                new PurchaseOrderItem { Quantity = 2, ReceivedQuantity = 1 }
            }
        };
        Assert.False(order.IsFullyReceived);

        order.Items.Last().ReceivedQuantity = 2;
        Assert.True(order.IsFullyReceived);
    }
}
