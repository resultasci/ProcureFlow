using ProcureFlow.Business.Scoring;
using ProcureFlow.Business.Validation;
using ProcureFlow.Entities.Documents;
using ProcureFlow.Entities.Suppliers;

namespace ProcureFlow.Tests.Business;

public class ScoringAndValidationTests
{
    private static Quotation Q(string supplier, decimal rating, decimal price, int days) => new()
    {
        Supplier = new Supplier { CompanyName = supplier, Rating = rating },
        DeliveryDays = days,
        Items = { new QuotationItem { Quantity = 1, UnitPrice = price, VatRate = 0 } }
    };

    [Fact]
    public void AgirlikliStrateji_DengeliTeklifiOnerir()
    {
        var quotations = new[]
        {
            Q("Ucuz ama yavaş", 3.0m, 100m, 30),
            Q("Biraz pahalı ama hızlı", 4.5m, 105m, 2)
        };

        var result = new WeightedScoringStrategy().Score(quotations);

        Assert.Equal("Biraz pahalı ama hızlı", result[0].SupplierName);
        Assert.True(result[0].IsRecommended);
        Assert.True(result.Single(r => r.SupplierName == "Ucuz ama yavaş").IsBestPrice);
    }

    [Fact]
    public void EnDusukFiyatStratejisi_EnUcuzuOnerir()
    {
        var quotations = new[] { Q("A", 5m, 120m, 1), Q("B", 1m, 100m, 40) };

        var result = new LowestPriceScoringStrategy().Score(quotations);

        Assert.Equal("B", result[0].SupplierName);
        Assert.Equal(100.0, result[0].TotalScore);
    }

    [Fact]
    public void AgirlikToplami_BirDegilseHataVerir()
        => Assert.Throws<ArgumentException>(() => new WeightedScoringStrategy(0.5, 0.5, 0.5));

    [Theory]
    [InlineData("123", false)]
    [InlineData("12345678AB", false)]
    [InlineData("1234567890", true)]
    [InlineData("12345678901", true)]
    public void TedarikciVergiNumarasi_Dogrulanir(string taxNumber, bool expectedValid)
    {
        var supplier = new Supplier { CompanyName = "Test", TaxNumber = taxNumber };
        Assert.Equal(expectedValid, new SupplierValidator().Validate(supplier).IsValid);
    }

    [Fact]
    public void TeklifDogrulayici_TumHatalariBirlikteRaporlar()
    {
        var quotation = new Quotation
        {
            DocumentDate = new DateTime(2026, 12, 7),
            ValidUntil = new DateTime(2026, 12, 1),
            DeliveryDays = -1
        };

        var result = new QuotationValidator().Validate(quotation);

        Assert.False(result.IsValid);
        Assert.True(result.Errors.Count >= 4);
    }
}
