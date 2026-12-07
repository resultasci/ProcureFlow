using ProcureFlow.Business.Common;
using ProcureFlow.Business.Services;
using ProcureFlow.Tests.Infrastructure;

namespace ProcureFlow.Tests.Business;

/// <summary>Parola sıfırlama, belge ekleri ve yedekleme yetkisi.</summary>
public class AccountAndAttachmentTests
{
    [Fact]
    public async Task ParolaSifirlama_GeciciParolaVerir_IlkGiriseZorunluDegisiklikIsaretler()
    {
        await using var env = await TestEnvironment.CreateAsync();
        env.SignIn(env.ItStaff);
        await Assert.ThrowsAsync<BusinessRuleException>(() => env.Get<EmployeeService>().ResetPasswordAsync(env.ItStaff.Id));

        env.SignIn(env.Admin);
        var temporary = await env.Get<EmployeeService>().ResetPasswordAsync(env.ItStaff.Id);
        Assert.Equal(10, temporary.Length);
        Assert.Contains(temporary, char.IsDigit);

        var auth = env.Get<AuthService>();
        auth.Logout();
        await Assert.ThrowsAsync<BusinessRuleException>(() => auth.LoginAsync("itstaff", "Parola123")); // eski parola geçersiz
        var user = await auth.LoginAsync("itstaff", temporary);
        Assert.True(user.MustChangePassword);

        await env.Get<EmployeeService>().ChangePasswordAsync(user.Id, temporary, "KendiParolam42");
        Assert.False((await env.Get<EmployeeService>().GetByIdAsync(user.Id)).MustChangePassword);
    }

    [Fact]
    public void GeciciParolalar_Rastgele()
        => Assert.Equal(20, Enumerable.Range(0, 20).Select(_ => EmployeeService.GenerateTemporaryPassword()).Distinct().Count());

    [Fact]
    public async Task Ekler_EklenirListelenirAcilir_YalnizcaEkleyenSiler()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var service = env.Get<AttachmentService>();
        env.SignIn(env.Buyer);
        var added = await service.AddAsync("PurchaseOrder", 7, @"C:\Belgeler\irsaliye.pdf", [1, 2, 3], "Kargo irsaliyesi");
        Assert.Equal("irsaliye.pdf", added.FileName);

        env.SignIn(env.ItStaff);
        var row = Assert.Single(await service.GetAsync("PurchaseOrder", 7));
        Assert.False(row.CanDelete);
        Assert.Equal([1, 2, 3], (await service.GetContentAsync(row.Id)).Content);
        await Assert.ThrowsAsync<BusinessRuleException>(() => service.DeleteAsync(row.Id));
        Assert.Empty(await service.GetAsync("PurchaseOrder", 8));

        env.SignIn(env.Admin);
        await service.DeleteAsync(row.Id);
        Assert.Empty(await service.GetAsync("PurchaseOrder", 7));
    }

    [Theory]
    [InlineData("kurulum.exe")]
    [InlineData("betik.ps1")]
    public async Task Ekler_CalistirilabilirDosyaReddedilir(string name)
    {
        await using var env = await TestEnvironment.CreateAsync();
        env.SignIn(env.Buyer);
        await Assert.ThrowsAsync<BusinessRuleException>(() => env.Get<AttachmentService>().AddAsync("Invoice", 1, name, [1]));
    }

    [Fact]
    public async Task Yedekleme_YalnizcaYonetici()
    {
        await using var env = await TestEnvironment.CreateAsync();
        env.SignIn(env.Buyer);
        await Assert.ThrowsAsync<BusinessRuleException>(() => env.Get<BackupService>().BackupAsync());

        env.SignIn(env.Admin); // bellek içi veritabanında yedek alınamaz; anlaşılır mesaj verilir
        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => env.Get<BackupService>().BackupAsync());
        Assert.Contains("SQL Server", ex.Message);
    }
}
