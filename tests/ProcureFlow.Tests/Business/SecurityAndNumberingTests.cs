using ProcureFlow.Business.Numbering;
using ProcureFlow.Business.Security;
using ProcureFlow.Entities.Documents;
using ProcureFlow.Tests.Infrastructure;

namespace ProcureFlow.Tests.Business;

public class SecurityAndNumberingTests
{
    [Fact]
    public void ParolaOzeti_DogruParolayiDogrularYanlisiReddeder()
    {
        var hasher = new Pbkdf2PasswordHasher();
        var hash = hasher.Hash("Gizli123");

        Assert.True(hasher.Verify("Gizli123", hash));
        Assert.False(hasher.Verify("gizli123", hash));
        Assert.DoesNotContain("Gizli123", hash);
    }

    [Fact]
    public void ParolaOzeti_AyniParolaIcinFarkliTuzKullanir()
    {
        var hasher = new Pbkdf2PasswordHasher();
        Assert.NotEqual(hasher.Hash("Gizli123"), hasher.Hash("Gizli123"));
    }

    [Fact]
    public async Task BelgeNumarasi_OnekVeYilaGoreSiraliUretilir()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var numbers = env.Get<IDocumentNumberGenerator>();

        Assert.Equal("TLP-2026-0001", await numbers.NextRequestNoAsync());
        Assert.Equal("TKL-2026-0001", await numbers.NextDocumentNoAsync<Quotation, QuotationItem>());
        Assert.Equal("FTR-2026-0001", await numbers.NextDocumentNoAsync<Invoice, InvoiceItem>());
    }
}
