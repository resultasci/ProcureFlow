# ProcureFlow — Satın Alma ve Tedarikçi Yönetim Sistemi

> Yapay zeka destekli, katmanlı mimariye sahip masaüstü satın alma (procurement) uygulaması.


## Amaç

Bir işletmenin satın alma sürecini uçtan uca yönetmek:

**Satın alma talebi → Tedarikçi teklifleri → Sipariş → Fatura**

## Kullanılan Teknolojiler

| Alan | Teknoloji |
|---|---|
| Dil / Platform | C# · .NET 9 · Windows Forms |
| Arayüz | DevExpress WinForms 26.1 (Fluent tasarım, AccordionControl, StepProgressBar, TileView, AlertControl) |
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

### Gereksinimler

| Bileşen | Sürüm / Not |
|---|---|
| İşletim sistemi | Windows 10 veya 11 |
| .NET SDK | 9.0 |
| IDE (isteğe bağlı) | Visual Studio 2022 (17.12+) veya Visual Studio 2026 — *.NET masaüstü geliştirme* iş yükü |
| Veritabanı | SQL Server **LocalDB** (Visual Studio ile gelir) veya SQL Server Express |
| DevExpress | WinForms 26.1 (lisanslı veya deneme sürümü kurulu olmalı; NuGet paketleri yerel DevExpress kaynağından gelir) |
| Yapay zeka (isteğe bağlı) | Google Gemini API anahtarı — [Google AI Studio](https://aistudio.google.com) üzerinden ücretsiz alınabilir |

### Adımlar

1. **Depoyu klonlayın**

   ```powershell
   git clone https://github.com/resultasci/ProcureFlow.git
   cd ProcureFlow
   ```

2. **Ayar dosyasını oluşturun.** Örnek dosyayı kopyalayın; `appsettings.json` git'e eklenmez.

   ```powershell
   Copy-Item src\ProcureFlow.WinUI\appsettings.example.json src\ProcureFlow.WinUI\appsettings.json
   ```

3. **Bağlantı dizesini kontrol edin.** Varsayılan değer LocalDB içindir. SQL Server Express kullanıyorsanız `ConnectionStrings:ProcureFlow` değerini örneğin şöyle değiştirin:

   ```json
   "ProcureFlow": "Server=.\SQLEXPRESS;Database=ProcureFlowDb;Trusted_Connection=True;TrustServerCertificate=True"
   ```

4. **(İsteğe bağlı) Yapay zeka anahtarını girin.** `appsettings.json` içindeki `Ai:ApiKey` alanına Gemini anahtarınızı yazın veya ortam değişkeni kullanın:

   ```powershell
   setx PROCUREFLOW_Ai__ApiKey "anahtarınız"
   ```

   Anahtar girilmezse uygulama çalışır; yalnızca yapay zeka butonları anahtarın nasıl tanımlanacağını anlatan bir uyarı gösterir.

5. **Çalıştırın.** Visual Studio'da `ProcureFlow.sln` açıp **F5**'e basın veya:

   ```powershell
   dotnet run --project src\ProcureFlow.WinUI
   ```

   İlk açılışta veritabanı migration'larla otomatik oluşturulur ve demo verisi yüklenir. Demo kullanıcılarıyla giriş yapabilirsiniz.

6. **Testleri çalıştırın** (veritabanı gerektirmez; bellek içi veritabanı kullanılır):

   ```powershell
   dotnet test
   ```

### Sorun Giderme

| Belirti | Çözüm |
|---|---|
| *Veritabanına bağlanılamadı* | `sqllocaldb info` ile LocalDB'nin kurulu olduğunu kontrol edin; Express kullanıyorsanız bağlantı dizesini güncelleyin. |
| DevExpress paketleri bulunamıyor | DevExpress 26.1 kurulumunu yapın; NuGet kaynaklarında *DevExpress 26.1 Local* görünmelidir (`dotnet nuget list source`). |
| *API anahtarı geçersiz* / *Model bulunamadı* | `Ai:ApiKey` değerini ve `Ai:Model` değerinin AI Studio'daki güncel model adlarından biri olduğunu kontrol edin. |
| Beklenmeyen hata | Ayrıntılar `%LOCALAPPDATA%\ProcureFlow\logs` klasörüne yazılır. |

## Arayüz

- Windows 11 (Fluent) tasarımlı ana pencere, daraltılabilir sol menü ve sayfa başlıkları
- Açık / koyu tema geçişi (seçim `%AppData%\ProcureFlow\ui.json` içinde saklanır)
- Türkçe DevExpress arayüz metinleri (arama paneli, sütun menüleri, mesaj kutuları)
- Durum rozetleri, boş liste mesajları, işlem sonrası bildirimler (toast)
- Klavye kısayolları: Ctrl+N yeni, F2 düzenle, F5 yenile, Esc yapay zeka panelini kapat
- Yapay zeka sonuçları ayrı pencere yerine sağdan açılan panelde

## Ekran Görüntüleri

| | |
|---|---|
| ![Gösterge paneli](docs/screenshots/01-gosterge-paneli.png) | ![Satın alma talepleri](docs/screenshots/02-satin-alma-talepleri.png) |
| **Gösterge paneli** — KPI kartları, aylık/kategori/tedarikçi harcamaları, bütçe kullanımı | **Satın alma talepleri** — durum rozetleri, süreç adım göstergesi, onay/ret |
| ![Teklif karşılaştırma](docs/screenshots/03-teklif-karsilastirma.png) | ![Yapay zeka teklif yorumu](docs/screenshots/08-yapay-zeka-teklif-yorumu.png) |
| **Teklif karşılaştırma** — strateji seçimi, skor bileşenleri grafiği | **Yapay zeka teklif yorumu** — Gemini karar notu sağ panelde |
| ![Siparişler](docs/screenshots/04-siparisler.png) | ![Faturalar](docs/screenshots/05-faturalar.png) |
| **Siparişler** — mal kabul, faturalama | **Faturalar** — vade takibi, kısmi ödeme |
| ![Tedarikçiler](docs/screenshots/06-tedarikciler.png) | ![Ürünler](docs/screenshots/07-urunler.png) |
| **Tedarikçiler** — kart ve liste görünümü, puan, yapay zeka risk analizi | **Ürünler** — kritik stok filtresi ve vurgusu |
| ![Giriş](docs/screenshots/00-giris.png) | ![Koyu tema](docs/screenshots/09-koyu-tema.png) |
| **Giriş** — iki bölmeli giriş ekranı, parolayı göster/gizle | **Koyu tema** — başlık çubuğundan tek tıkla geçiş, tercih hatırlanır |
| ![Satır içi doğrulama](docs/screenshots/10-dogrulama.png) | |
| **Satır içi doğrulama** — hatalı alanlar işaretlenir, özet formun üstünde gösterilir | |
