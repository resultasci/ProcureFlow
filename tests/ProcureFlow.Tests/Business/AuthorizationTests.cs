using ProcureFlow.Business.Common;
using ProcureFlow.Business.Services;
using ProcureFlow.Entities.Catalog;
using ProcureFlow.Tests.Infrastructure;

namespace ProcureFlow.Tests.Business;

/// <summary>Tanım ekranlarının (ürün, tedarikçi, kategori, departman, personel) yetki kuralları.</summary>
public class AuthorizationTests
{
    [Fact]
    public async Task Personel_UrunVeTedarikciDegistiremez_AmaGorebilir()
    {
        await using var env = await TestEnvironment.CreateAsync();
        env.SignIn(env.ItStaff);
        var products = env.Get<ProductService>();

        Assert.False(products.CanModify);
        Assert.NotEmpty(await products.GetAllAsync());
        var mouse = await products.GetByIdAsync(env.Mouse.Id);
        mouse.EstimatedUnitPrice = 1;
        await Assert.ThrowsAsync<BusinessRuleException>(() => products.UpdateAsync(mouse));
        await Assert.ThrowsAsync<BusinessRuleException>(() => products.DeleteAsync(env.Mouse.Id));
        await Assert.ThrowsAsync<BusinessRuleException>(() => env.Get<SupplierService>().DeleteAsync(env.SupplierA.Id));
        await Assert.ThrowsAsync<BusinessRuleException>(() => env.Get<CategoryService>().AddAsync(new Category { Name = "Yeni" }));
        await Assert.ThrowsAsync<BusinessRuleException>(() => env.Get<SupplierService>().SetCategoriesAsync(env.SupplierA.Id, []));
    }

    [Fact]
    public async Task SatinAlmaci_UrunEkler_AmaPersonelYonetemez()
    {
        await using var env = await TestEnvironment.CreateAsync();
        env.SignIn(env.Buyer);
        Assert.True(env.Get<ProductService>().CanModify);
        await env.Get<CategoryService>().AddAsync(new Category { Name = "Kırtasiye" });

        Assert.False(env.Get<EmployeeService>().CanModify);
        Assert.False(env.Get<DepartmentService>().CanModify);
        await Assert.ThrowsAsync<BusinessRuleException>(() => env.Get<DepartmentService>().DeleteAsync(env.Hr.Id));
    }

    [Fact]
    public async Task Parola_YalnizcaKendiHesabindaDegistirilir()
    {
        await using var env = await TestEnvironment.CreateAsync();
        env.SignIn(env.ItStaff);
        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            env.Get<EmployeeService>().ChangePasswordAsync(env.Admin.Id, "x", "YeniParola123"));
    }
}
