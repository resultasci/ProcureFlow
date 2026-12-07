using ProcureFlow.Business.Common;
using ProcureFlow.Business.Import;
using ProcureFlow.Business.Services;
using ProcureFlow.Entities.Enums;
using ProcureFlow.Tests.Infrastructure;

namespace ProcureFlow.Tests.Business;

/// <summary>Excel'den ürün/tedarikçi içe aktarma: önizleme, doğrulama, ekle/güncelle.</summary>
public class ImportTests
{
    private static ImportTable Table(params string?[][] rows) => ImportTable.FromRows(rows.Select(r => (IReadOnlyList<string?>)r));

    [Fact]
    public async Task Urunler_OnizlemeYazmaz_OnaydaGecerliSatirlariKaydeder()
    {
        await using var env = await TestEnvironment.CreateAsync();
        env.SignIn(env.Buyer);
        var import = env.Get<CatalogImportService>();
        var table = Table(
            ["ürün kodu", "AD", "Kategori", "birim", "Birim Fiyat", "Stok", "Kritik Stok"],
            ["KLV-1", "Klavye", "donanım", "adet", "1.250,50", "3", "2"],
            ["MS", "Mouse", "Donanım", null, "650", null, null],        // var olan: fiyat değişir
            ["LPT", null, "Donanım", null, null, null, null],           // var olan: değişiklik yok
            [null, null, null, null, null, null, null],                 // boş satır atlanır
            ["KLV-2", "Kulaklık", "Mobilya", "kg", "abc", null, null],  // hatalı
            ["KLV-1", "Tekrar", "Donanım", null, null, null, null]);    // dosyada tekrar

        var preview = await import.ImportProductsAsync(table, commit: false);
        Assert.Equal((1, 1, 1, 2), (preview.Added, preview.Updated, preview.Unchanged, preview.Errors));
        Assert.Contains("Fiyat: 500 → 650", preview.Rows.Single(r => r.Key == "MS").Message);
        var bad = preview.Rows.Single(r => r.Key == "KLV-2");
        Assert.Equal(6, bad.RowNumber);
        Assert.Contains("'Mobilya' adlı kategori", bad.Message);
        Assert.Contains("'abc' sayı değil", bad.Message);
        Assert.DoesNotContain(await env.Get<ProductService>().GetAllAsync(), p => p.Code == "KLV-1");

        var result = await import.ImportProductsAsync(table, commit: true);
        Assert.True(result.Committed);
        var products = await env.Get<ProductService>().GetAllAsync();
        var klavye = products.Single(p => p.Code == "KLV-1");
        Assert.Equal(1250.50m, klavye.EstimatedUnitPrice);
        Assert.Equal(UnitType.Adet, klavye.Unit);
        Assert.Equal(650m, products.Single(p => p.Code == "MS").EstimatedUnitPrice);
        Assert.Equal(10m, products.Single(p => p.Code == "MS").StockQuantity); // boş hücre mevcut değeri korur
    }

    [Fact]
    public async Task Tedarikciler_VergiNoIleEslesir_KategorileriAtar()
    {
        await using var env = await TestEnvironment.CreateAsync();
        env.SignIn(env.Admin);
        var table = Table(
            ["Firma", "VKN", "E-posta", "Puan", "Kategoriler", "Şehir"],
            ["Gama Ltd.", "333333333", "info@gama.com", "4,2", "Donanım", "Ankara"],  // 9 hane: baştaki 0 onarılır
            ["Alfa", "1111111111", null, null, null, "İzmir"],
            ["Delta", "12345", "gecersiz", "7", null, null]);

        var result = await env.Get<CatalogImportService>().ImportSuppliersAsync(table, commit: true);
        Assert.Equal((1, 1, 1), (result.Added, result.Updated, result.Errors));
        var delta = result.Rows.Single(r => r.Name == "Delta");
        Assert.Contains("Puan 0–5", delta.Message);

        var suppliers = await env.Get<SupplierService>().GetAllAsync();
        var gama = suppliers.Single(s => s.TaxNumber == "0333333333");
        Assert.Equal(4.2m, gama.Rating);
        Assert.Equal("Donanım", Assert.Single(gama.Categories).Name);
        var alfa = suppliers.Single(s => s.TaxNumber == "1111111111");
        Assert.Equal("İzmir", alfa.City);
        Assert.Equal(4.5m, alfa.Rating);
    }

    [Fact]
    public async Task ZorunluSutunYoksa_HangisiEksikSoyler()
    {
        await using var env = await TestEnvironment.CreateAsync();
        env.SignIn(env.Buyer);
        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() =>
            env.Get<CatalogImportService>().ImportProductsAsync(Table(["Kod", "Fiyat"], ["X", "1"]), commit: false));
        Assert.Contains("Ad, Kategori", ex.Message);
    }

    [Fact]
    public async Task IceAktarma_YetkiIster()
    {
        await using var env = await TestEnvironment.CreateAsync();
        env.SignIn(env.ItStaff);
        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            env.Get<CatalogImportService>().ImportProductsAsync(Table(["Kod", "Ad", "Kategori"]), commit: false));
    }

    [Theory]
    [InlineData("1.250,50", 1250.50)]
    [InlineData("1250.5", 1250.5)]
    [InlineData("1,250.50", 1250.50)]
    [InlineData("₺ 99,9", 99.9)]
    public void SayiBicimleri(string text, double expected)
        => Assert.Equal((decimal)expected, CatalogImportService.ParseNumber(text));
}
