# ProcureFlow — Satın Alma ve Tedarikçi Yönetim Sistemi

> Yapay zeka destekli, katmanlı mimariye sahip masaüstü satın alma (procurement) uygulaması.

🚧 **Geliştirme aşamasında**

## Amaç

Bir işletmenin satın alma sürecini uçtan uca yönetmek:

**Satın alma talebi → Tedarikçi teklifleri → Sipariş → Fatura**

## Kullanılan Teknolojiler

| Alan | Teknoloji |
|---|---|
| Dil / Platform | C# · .NET 9 · Windows Forms |
| Arayüz | DevExpress WinForms 25.1 |
| Veritabanı | Microsoft SQL Server (Express / LocalDB) |
| ORM | Entity Framework Core 9 (Code-First) |
| Yapay Zeka | Google Gemini API |
| Test | xUnit |

## Proje Yapısı

```
src/
├── ProcureFlow.Entities     → Varlık (entity) sınıfları, enum'lar
├── ProcureFlow.DataAccess   → DbContext, generic repository, migration'lar
├── ProcureFlow.Business     → İş kuralları, doğrulama, yapay zeka servisleri
└── ProcureFlow.WinUI        → DevExpress arayüzü
tests/
└── ProcureFlow.Tests        → Birim testleri
```

## Veritabanı Tasarımı

EF Core Code-First ile oluşturulur; 14 tablo, 22 yabancı anahtar ilişkisi. Silinen kayıtlar fiziksel olarak silinmez (soft delete).

```mermaid
erDiagram
    Departments ||--o{ Employees : "çalışır"
    Departments ||--o{ PurchaseRequests : "talep eder"
    Employees ||--o{ PurchaseRequests : "oluşturur / onaylar"
    Categories ||--o{ Products : "içerir"
    Suppliers }o--o{ Categories : "SupplierCategories"
    PurchaseRequests ||--|{ PurchaseRequestItems : "kalemler"
    PurchaseRequests ||--o{ Quotations : "teklif alır"
    Suppliers ||--o{ Quotations : "verir"
    Quotations ||--|{ QuotationItems : "kalemler"
    Quotations |o--o{ PurchaseOrders : "siparişe dönüşür"
    Suppliers ||--o{ PurchaseOrders : "alır"
    PurchaseOrders ||--|{ PurchaseOrderItems : "kalemler"
    PurchaseOrders ||--o{ Invoices : "faturalanır"
    Invoices ||--|{ InvoiceItems : "kalemler"
    Products ||--o{ PurchaseRequestItems : ""
    Products ||--o{ QuotationItems : ""
    Products ||--o{ PurchaseOrderItems : ""
    Products ||--o{ InvoiceItems : ""
```

## Tasarım İlkeleri

| Kavram | Projedeki karşılığı |
|---|---|
| Soyut sınıf | `BaseEntity`, `Person`, `LineItem`, `CommercialDocument<TItem>` |
| Kalıtım | `Employee : Person`, `Quotation / PurchaseOrder / Invoice : CommercialDocument<TItem>` |
| Çok biçimlilik | `DocumentPrefix`, `DocumentTypeName` (abstract), `DiscountRate` (virtual) |
| Arayüz | `IAuditable`, `ISoftDeletable`, `IRepository<T>`, `IValidator<T>`, `IQuotationScoringStrategy`, `IAiTextGenerator` |
| Generic yapılar | `CommercialDocument<TItem>`, `Repository<T>`, `CommercialDocumentConfiguration<TDoc, TItem>` |
| Kapsülleme | `Supplier.Rating` (0–5 doğrulaması), `Person.Email` (normalize) |

## İş Kuralları

- **Talep onay akışı:** Taslak → Onay Bekliyor → Onaylandı/Reddedildi → Teklif Aşamasında → Sipariş Verildi → Tamamlandı. Geçişler bir durum makinesiyle denetlenir; geçersiz geçişler engellenir.
- **Yetki:** Departman yöneticisi yalnızca kendi departmanının taleplerini onaylar; kimse kendi talebini onaylayamaz (genel yönetici hariç). Ret işleminde gerekçe zorunludur.
- **Bütçe kontrolü:** Onaylanan talepler departmanın yıllık bütçesinden düşülür; bütçeyi aşan talep onaylanamaz.
- **Teklif karşılaştırma:** Teklifler fiyat (%60), teslim süresi (%25) ve tedarikçi puanına (%15) göre puanlanır. Strateji değiştirilebilir (Strategy deseni): *Ağırlıklı*, *En Düşük Fiyat*, *Hızlı Teslimat*.
- **Siparişe dönüşüm:** Kabul edilen teklif tek işlemde siparişe dönüşür, diğer teklifler otomatik reddedilir.
- **Mal kabul:** Kısmi teslimat desteklenir; teslim alınan miktarlar ürün stoğuna eklenir, fazla teslimat engellenir.
- **Fatura ve ödeme:** Yalnızca teslim alınan miktarlar faturalanır; kısmi ödeme, vade takibi ve gecikmiş fatura listesi vardır.
- **Güvenlik:** Parolalar PBKDF2-SHA256 ile tuzlanarak özetlenir, düz metin saklanmaz.

## Yapay Zeka Özellikleri (Google Gemini)

| Ekran | Özellik |
|---|---|
| Teklif Karşılaştırma | **Yapay Zeka Yorumu:** Puanlama sonucunu yorumlar; önerilen teklifin gerekçesini, riskleri ve pazarlık önerisini yazar. |
| Satın Alma Talebi | **Yapay Zeka ile Doldur:** Serbest metinle anlatılan ihtiyaçtan (ör. *"4 yeni yazılımcı için dizüstü ve monitör"*) katalogdaki ürünlerle talep kalemleri üretir. |
| Tedarikçiler | **Risk Analizi:** Teklif kazanma oranı, rakiplere göre fiyat farkı, geciken siparişler ve fatura geçmişine göre risk değerlendirmesi yapar. |
| Gösterge Paneli | **Yönetici Özeti:** Harcama eğilimi, bütçe kullanımı ve kritik stoklardan yönetime kısa durum raporu çıkarır. |

Tasarım ilkeleri:

- **Sağlayıcıdan bağımsız:** İş katmanı yalnızca `IAiTextGenerator` arayüzünü bilir; `GeminiTextGenerator` bu arayüzün bir uygulamasıdır. Testlerde sahte sağlayıcı kullanılır.
- **Uydurmaya karşı doğrulama:** Talep önerileri JSON olarak alınır; katalogda bulunmayan ürün kodları ayıklanır.
- **Veri gizliliği:** Modele personel adı, kullanıcı adı, e-posta veya telefon gönderilmez; yalnızca işle ilgili özet veriler gönderilir.
- **Anahtar güvenliği:** API anahtarı repoda yer almaz (bkz. Kurulum); istekte URL yerine HTTP başlığında gönderilir.
- **Karar desteği:** Çıktılar öneri niteliğindedir; onay, kabul ve ret kararları her zaman kullanıcıdadır.

## Demo Kullanıcıları

İlk açılışta veritabanı boşsa kurgusal demo verisi (son 6 aya yayılmış talepler, teklifler, siparişler, faturalar) otomatik yüklenir.

| Kullanıcı adı | Parola | Rol |
|---|---|---|
| `admin` | `Admin123!` | Yönetici |
| `satinalma` | `Satin123!` | Satın Alma Uzmanı |
| `bt.mudur` | `Mudur123!` | Departman Yöneticisi (BT) |
| `personel` | `Personel123!` | Personel (BT) |

> Bu hesaplar yalnızca yerel demo veritabanı içindir.

## Testler

56 birim/entegrasyon testi: belge hesaplamaları, doğrulama kuralları, parola özeti, numaralandırma, onay akışı, bütçe kontrolü, uçtan uca satın alma süreci ve yapay zeka katmanı (sahte HTTP yanıtlarıyla, gerçek API çağrılmadan).

```powershell
dotnet test
```

## Kurulum

_Proje tamamlandığında eklenecek._
