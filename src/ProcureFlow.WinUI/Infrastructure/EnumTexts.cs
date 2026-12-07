using ProcureFlow.Entities.Enums;

namespace ProcureFlow.WinUI.Infrastructure;

/// <summary>Enum değerlerinin kullanıcıya gösterilen Türkçe karşılıkları.</summary>
public static class EnumTexts
{
    private static readonly Dictionary<Enum, string> Texts = new()
    {
        [UserRole.Personel] = "Personel",
        [UserRole.DepartmanYoneticisi] = "Departman Yöneticisi",
        [UserRole.SatinAlmaUzmani] = "Satın Alma Uzmanı",
        [UserRole.Yonetici] = "Yönetici",

        [UnitType.Adet] = "Adet",
        [UnitType.Kilogram] = "Kilogram",
        [UnitType.Litre] = "Litre",
        [UnitType.Metre] = "Metre",
        [UnitType.Kutu] = "Kutu",
        [UnitType.Paket] = "Paket",

        [RequestStatus.Taslak] = "Taslak",
        [RequestStatus.OnayBekliyor] = "Onay Bekliyor",
        [RequestStatus.Onaylandi] = "Onaylandı",
        [RequestStatus.Reddedildi] = "Reddedildi",
        [RequestStatus.TeklifAsamasinda] = "Teklif Aşamasında",
        [RequestStatus.SiparisVerildi] = "Sipariş Verildi",
        [RequestStatus.Tamamlandi] = "Tamamlandı",
        [RequestStatus.IptalEdildi] = "İptal Edildi",

        [QuotationStatus.Beklemede] = "Beklemede",
        [QuotationStatus.KabulEdildi] = "Kabul Edildi",
        [QuotationStatus.Reddedildi] = "Reddedildi",
        [QuotationStatus.SuresiDoldu] = "Süresi Doldu",

        [OrderStatus.Olusturuldu] = "Oluşturuldu",
        [OrderStatus.TedarikciyeGonderildi] = "Tedarikçiye Gönderildi",
        [OrderStatus.KismenTeslimAlindi] = "Kısmen Teslim Alındı",
        [OrderStatus.TeslimAlindi] = "Teslim Alındı",
        [OrderStatus.IptalEdildi] = "İptal Edildi",

        [InvoiceStatus.Odenmedi] = "Ödenmedi",
        [InvoiceStatus.KismenOdendi] = "Kısmen Ödendi",
        [InvoiceStatus.Odendi] = "Ödendi",
        [InvoiceStatus.Iptal] = "İptal"
    };

    public static string Get(Enum value) => Texts.TryGetValue(value, out var text) ? text : value.ToString();

    /// <summary>Açılır listelerde kullanılmak üzere enum değerleri ve metinleri.</summary>
    public static List<EnumItem> Items<TEnum>() where TEnum : struct, Enum
        => Enum.GetValues<TEnum>().Select(v => new EnumItem(v, Get(v))).ToList();
}

public sealed record EnumItem(object Value, string Text);
