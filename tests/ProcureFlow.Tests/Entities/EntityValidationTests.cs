using ProcureFlow.Entities.Catalog;
using ProcureFlow.Entities.Organization;
using ProcureFlow.Entities.Suppliers;

namespace ProcureFlow.Tests.Entities;

public class EntityValidationTests
{
    [Theory]
    [InlineData(-0.5)]
    [InlineData(5.1)]
    public void TedarikciPuani_AralikDisindaysaHataVerir(double rating)
    {
        var supplier = new Supplier();
        Assert.Throws<ArgumentOutOfRangeException>(() => supplier.Rating = (decimal)rating);
    }

    [Fact]
    public void Eposta_KucukHarfeVeBosluksuzHaleGetirilir()
    {
        var employee = new Employee { Email = "  Ali.Veli@Firma.COM " };
        Assert.Equal("ali.veli@firma.com", employee.Email);
    }

    [Fact]
    public void Urun_KritikStokAltindaysaIsaretlenir()
    {
        var product = new Product { StockQuantity = 3, MinimumStockLevel = 5 };
        Assert.True(product.IsBelowMinimumStock);
    }
}
