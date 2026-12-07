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

EF Core Code-First ile oluşturulur; 17 tablo, 25 yabancı anahtar ilişkisi. Silinen kayıtlar fiziksel olarak silinmez (soft delete).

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
    PurchaseRequests ||--o{ RequestApprovals : "imzalar"
    Employees ||--o{ RequestApprovals : "onaylar"
    Employees ||--o{ Attachments : "yükler"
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

| Tasarım deseni | Nerede |
|---|---|
| Strategy | Teklif puanlama (`IQuotationScoringStrategy`: ağırlıklı, en düşük fiyat, hızlı teslimat) |
| Chain of Responsibility | Çok seviyeli onay (`ApprovalHandler` → `DepartmentManagerApproval` → `GeneralManagerApproval`) |
| Template Method | PDF belgeleri (`DocumentReport<TDocument, TItem>`: ortak antet/tablo/toplam, alt sınıf başlık ve satırları verir) |
| Interceptor | Hareket geçmişi (`AuditSaveChangesInterceptor`) |
| Repository + Unit of Work | `IRepository<T>` / `DbContext` |
| Dependency Injection | Tüm servisler, bildirim kaynakları (`IEnumerable<INotificationSource>`) |

## İş Kuralları

- **Talep onay akışı:** Taslak → Onay Bekliyor → Onaylandı/Reddedildi → Teklif Aşamasında → Sipariş Verildi → Tamamlandı. Geçişler bir durum makinesiyle denetlenir; geçersiz geçişler engellenir.
- **Çok seviyeli onay (Sorumluluk Zinciri):** 50.000 ₺'ye kadar talepleri departman yöneticisi, üstünü ek olarak genel müdür onaylar. Her imza ayrı kaydedilir; ret ya da yeniden gönderimde imzalar geçersiz sayılır. Eşik `ApprovalPolicy` ile ayarlanır.
- **Yetki:** Departman yöneticisi yalnızca kendi departmanının taleplerini onaylar; kimse kendi talebini onaylayamaz (genel yönetici hariç). Ret işleminde gerekçe zorunludur.
- **Bütçe kontrolü:** Onaylanan talepler departmanın yıllık bütçesinden düşülür; bütçeyi aşan talep onaylanamaz. Kullanım %80'i geçince ya da bekleyen taleplerle aşılacaksa uyarı verilir.
- **Teklif karşılaştırma:** Teklifler fiyat (%60), teslim süresi (%25) ve tedarikçi puanına (%15) göre puanlanır. Strateji değiştirilebilir (Strategy deseni): *Ağırlıklı*, *En Düşük Fiyat*, *Hızlı Teslimat*.
- **Siparişe dönüşüm:** Kabul edilen teklif tek işlemde siparişe dönüşür, diğer teklifler otomatik reddedilir.
- **Mal kabul:** Kısmi teslimat desteklenir; teslim alınan miktarlar ürün stoğuna eklenir, fazla teslimat engellenir.
- **Fatura ve ödeme:** Yalnızca teslim alınan miktarlar faturalanır; kısmi ödeme, vade takibi ve gecikmiş fatura listesi vardır.
- **Güvenlik:** Parolalar PBKDF2-SHA256 ile tuzlanarak özetlenir, düz metin saklanmaz.
- **Hareket geçmişi:** Her ekleme, güncelleme ve silme bir EF Core ara katmanı (`SaveChangesInterceptor`) tarafından kim / ne zaman / hangi alan eski → yeni biçiminde otomatik kaydedilir. Parola değeri yazılmaz.

## Yönetim ve Analiz

| Ekran | Ne yapar |
|---|---|
| **Bildirim merkezi** | Başlıktaki zil, kullanıcının rolüne göre bekleyen işleri sayar: onayını bekleyen talepler, vadesi yaklaşan/geçen faturalar, kritik stok, geciken siparişler, süresi dolan teklifler, bütçe eşiği, performansı düşen tedarikçiler. Bildirime tıklamak ilgili ekranı açıp kaydı seçer. |
| **Bütçe Yönetimi** | Departman başına yıllık bütçe, onaylı taahhüt, onay bekleyen, kalan, kullanım çubuğu ve bugünkü hızla yıl sonu tahmini. Dağılım grafiği ve birikimli harcama-bütçe çizgisi. |
| **Tedarikçi Performansı** | Zamanında teslim oranı, ortalama gecikme, piyasa ortalamasına göre fiyat sapması, iptal ve teklif kazanma oranlarından otomatik puan (0–5) ve A–D notu. Az veriyle uç puanları önlemek için Bayes düzeltmesi kullanılır. *Puanları Uygula* ile tedarikçi puanı güncellenir ve teklif karşılaştırma bu puanı kullanır. |
| **Hareket Geçmişi** | Yönetici için sistemdeki tüm değişikliklerin dökümü. Talep, sipariş, fatura ve tanım ekranlarındaki *Geçmiş* düğmesi tek kaydın zaman çizelgesini (kalemleri ve imzalarıyla) açar. |
| **Belgeler (PDF)** | Sipariş formu, fatura dökümü ve teklif karşılaştırma raporu imza alanlarıyla yazdırılır ya da PDF'e aktarılır (Ctrl+P). |
| **Profilim** | Hesap bilgileri ve parola değiştirme. |
| **Excel'den Al** | Ürün ve tedarikçi listeleri Excel (.xlsx) veya CSV dosyasından toplu yüklenir. Önce önizleme gösterilir (eklenecek / güncellenecek / hatalı satırlar), onaylanınca tek işlemde kaydedilir. Eşleştirme ürün kodu ya da vergi numarasıyla yapılır; boş şablon indirilebilir. |
| **Belge ekleri** | Talep, teklif, sipariş ve faturaya dosya (ör. tedarikçinin PDF teklifi, irsaliye) eklenir; sürükle-bırak desteklenir. Çalıştırılabilir dosyalar engellenir, sınır 10 MB'tır. |
| **Yapay Zekaya Sor** | Başlık çubuğundan doğal dille soru sorulur (*"Bu yıl en çok hangi tedarikçiye ödeme yaptık?"*). Ayrıntılar aşağıda. |
| **Yedekleme** | Yönetici tek tıkla veritabanı yedeği alır (`Belgeler\ProcureFlow\Yedekler`). |
| **E-posta bildirimleri** | Talep onaya gönderildiğinde onaylayıcıya, onaylanınca/reddedilince talep sahibine e-posta gider (isteğe bağlı, varsayılan kapalı). |
| **Parola sıfırlama** | Parolasını unutan personele yönetici geçici parola verir; kullanıcı ilk girişte yeni parola belirlemek zorundadır. |

### Roller ve yetkiler

Yetki kontrolleri yalnızca arayüzde değil, iş katmanında da yapılır; yetkisiz bir işlem servis seviyesinde reddedilir.

| İşlem | Personel | Departman Yöneticisi | Satın Alma Uzmanı | Yönetici |
|---|:-:|:-:|:-:|:-:|
| Talep oluşturma | ✓ | ✓ | ✓ | ✓ |
| Talep onaylama | | kendi departmanı | | ✓ |
| Teklif, sipariş, fatura | | | ✓ | ✓ |
| Ürün, kategori, tedarikçi tanımları ve Excel'den alma | | | ✓ | ✓ |
| Departman, personel, parola sıfırlama | | | | ✓ |
| Bütçe, hareket geçmişi, yedekleme | | | | ✓ |

### Aynı kaydı iki kişi düzenlerse

Her tabloda bir sürüm sütunu (`rowversion`) vardır. İki kullanıcı aynı talebi aynı anda açıp kaydederse ikinci kayıt sessizce birincinin üzerine yazmaz; kullanıcıya *"Bu kayıt siz düzenlerken başka biri tarafından değiştirildi"* uyarısı gösterilir ve liste en güncel hâliyle yenilenir.

## Yapay Zeka Özellikleri (Google Gemini)

| Ekran | Özellik |
|---|---|
| Teklif Karşılaştırma | **Yapay Zeka Yorumu:** Puanlama sonucunu yorumlar; önerilen teklifin gerekçesini, riskleri ve pazarlık önerisini yazar. |
| Satın Alma Talebi | **Yapay Zeka ile Doldur:** Serbest metinle anlatılan ihtiyaçtan (ör. *"4 yeni yazılımcı için dizüstü ve monitör"*) katalogdaki ürünlerle talep kalemleri üretir. |
| Tedarikçiler | **Risk Analizi:** Teklif kazanma oranı, rakiplere göre fiyat farkı, geciken siparişler ve fatura geçmişine göre risk değerlendirmesi yapar. |
| Gösterge Paneli | **Yönetici Özeti:** Harcama eğilimi, bütçe kullanımı ve kritik stoklardan yönetime kısa durum raporu çıkarır. |
| Başlık çubuğu | **Yapay Zekaya Sor:** Serbest soru sorulur. Model önce izinli sorgu listesinden hangi verilerin gerektiğini seçer (ör. `tedarikci_harcama`, `departman_butce`), uygulama bu sorguları kendisi çalıştırır, model de yalnızca bu verilere dayanarak cevap verir. Cevabın altında *Kullanılan veriler* listelenir. |

Tasarım ilkeleri:

- **Sağlayıcıdan bağımsız:** İş katmanı yalnızca `IAiTextGenerator` arayüzünü bilir; `GeminiTextGenerator` bu arayüzün bir uygulamasıdır. Testlerde sahte sağlayıcı kullanılır.
- **Uydurmaya karşı doğrulama:** Talep önerileri JSON olarak alınır; katalogda bulunmayan ürün kodları ayıklanır.
- **Veri gizliliği:** Modele personel adı, kullanıcı adı, e-posta veya telefon gönderilmez; yalnızca işle ilgili özet veriler gönderilir.
- **Anahtar güvenliği:** API anahtarı repoda yer almaz (bkz. Kurulum); istekte URL yerine HTTP başlığında gönderilir.
- **SQL üretilmez:** *Yapay Zekaya Sor* modelin yazdığı sorguyu çalıştırmaz; yalnızca önceden tanımlı, kullanıcının rolüne göre süzülmüş sorgulardan seçim yapar. Personel kendi departmanının verisinden fazlasını göremez.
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

124 birim/entegrasyon testi: belge hesaplamaları, doğrulama kuralları, parola özeti, numaralandırma, onay akışı ve çok seviyeli onay zinciri, bütçe raporu ve eşikleri, hareket geçmişi, bildirimler, tedarikçi performans puanı, uçtan uca satın alma süreci, eşzamanlı düzenleme çakışması, Excel'den alma, rol yetkileri, parola sıfırlama, belge ekleri, e-posta bildirimleri ve yapay zeka katmanı (sahte HTTP yanıtlarıyla, gerçek API çağrılmadan).

Testlerin çoğu bellek içi veritabanında çalışır. `Integration/SqlServerTests` ise gerçek SQL Server LocalDB üzerinde geçici bir veritabanı oluşturup migration'ları, sürüm sütununu ve yedeklemeyi dener, sonra veritabanını siler. LocalDB kurulu değilse bu testler atlanır.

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

6. **Testleri çalıştırın** (çoğu bellek içi veritabanı kullanır; SQL Server testleri LocalDB yoksa atlanır):

   ```powershell
   dotnet test
   ```

### Başka bir bilgisayara kurulum (paket)

Kaynak koddan derlemeden çalıştırmak için tek bir zip paketi hazırlanabilir:

```powershell
.\publish.ps1
```

Komut testleri çalıştırır ve `artifacts\ProcureFlow-win-x64.zip` dosyasını üretir. Paket .NET kurulu olmayan bilgisayarda da çalışır. Gizli bilgi içerebilecek `appsettings.json` pakete **konmaz**.

Hedef bilgisayarda zip'i bir klasöre açıp `ProcureFlow.WinUI.exe`'yi çalıştırın. Veritabanına ulaşılamazsa **Veritabanı Kurulumu** ekranı açılır:

- LocalDB veya SQL Server (sunucu adı, Windows ya da SQL kimlik doğrulaması) seçilir.
- *Bağlantıyı Test Et* ile bağlantı denenir.
- *Kaydet ve Devam Et* ile ayar `%LOCALAPPDATA%\ProcureFlow\appsettings.json` dosyasına yazılır; veritabanı ilk açılışta otomatik oluşturulur.

> Not: DevExpress deneme lisansı paketin başkalarına dağıtılmasına izin vermez. Paketi dağıtmak için lisanslı DevExpress kurulumuyla derlenmesi gerekir.

### Yapılandırma

Ayarlar şu sırayla okunur (sonraki öncekini ezer): uygulama klasöründeki `appsettings.json` → `%LOCALAPPDATA%\ProcureFlow\appsettings.json` → `PROCUREFLOW_` ile başlayan ortam değişkenleri (`:` yerine `__` yazılır).

| Bölüm | Alan | Açıklama |
|---|---|---|
| `ConnectionStrings` | `ProcureFlow` | SQL Server bağlantı dizesi |
| `App` | `SeedDemoData` | Boş veritabanına demo verisi yüklensin mi |
| `Ai` | `Model`, `ApiKey` | Gemini model adı ve anahtar (`PROCUREFLOW_Ai__ApiKey`) |
| `Email` | `Enabled`, `Host`, `Port`, `UseSsl`, `UserName`, `Password`, `FromAddress`, `FromName` | SMTP ayarları. Varsayılan kapalıdır. Parolayı dosyaya yazmak yerine `PROCUREFLOW_Email__Password` ortam değişkeni önerilir. Gönderim arka planda yapılır; hata olursa iş akışı durmaz, ayrıntı `%LOCALAPPDATA%\ProcureFlow\email.log` dosyasına yazılır. |

### Yedekleme ve geri yükleme

Yönetici **Organizasyon → Yedekleme** ekranından *Şimdi Yedekle* ile yedek alır. Yedekler `Belgeler\ProcureFlow\Yedekler` klasörüne tarih-saat adlı `.bak` dosyası olarak kaydedilir (`COPY_ONLY`, mevcut yedek zincirini bozmaz). Haftada en az bir kez yedek alınması ve dosyanın başka bir diske kopyalanması önerilir.

Geri yüklemek için uygulamayı kapatıp şu komutu çalıştırın (dosya adını kendi yedeğinizle değiştirin):

```powershell
sqlcmd -S "(localdb)\MSSQLLocalDB" -Q "RESTORE DATABASE ProcureFlowDb FROM DISK = N'C:\Users\<kullanıcı>\Documents\ProcureFlow\Yedekler\ProcureFlowDb_20261208_153000.bak' WITH REPLACE"
```

SQL Server Express kullanıyorsanız `-S ".\SQLEXPRESS"` yazın. SQL Server Management Studio'da *Databases → Restore Database* menüsü de kullanılabilir.

### Sorun Giderme

| Belirti | Çözüm |
|---|---|
| *Veritabanına bağlanılamadı* | Açılan kurulum ekranından sunucuyu seçip *Bağlantıyı Test Et* deyin. `sqllocaldb info` ile LocalDB'nin kurulu olduğunu kontrol edin; Express kullanıyorsanız bağlantı dizesini güncelleyin. |
| DevExpress paketleri bulunamıyor | DevExpress 26.1 kurulumunu yapın; NuGet kaynaklarında *DevExpress 26.1 Local* görünmelidir (`dotnet nuget list source`). |
| *API anahtarı geçersiz* / *Model bulunamadı* | `Ai:ApiKey` değerini ve `Ai:Model` değerinin AI Studio'daki güncel model adlarından biri olduğunu kontrol edin. |
| Beklenmeyen hata | Ayrıntılar `%LOCALAPPDATA%\ProcureFlow\logs` klasörüne yazılır. |

## Arayüz

- Windows 11 (Fluent) tasarımlı ana pencere, daraltılabilir sol menü ve sayfa başlıkları
- Açık / koyu tema geçişi (seçim `%AppData%\ProcureFlow\ui.json` içinde saklanır)
- Türkçe DevExpress arayüz metinleri (arama paneli, sütun menüleri, mesaj kutuları)
- Durum rozetleri, boş liste mesajları, işlem sonrası bildirimler (toast)
- Klavye kısayolları: Ctrl+N yeni, F2 düzenle, F5 yenile, Ctrl+P belge yazdır, Esc sağ paneli kapat
- Yapay zeka sonuçları ayrı pencere yerine sağdan açılan panelde
- Başlık çubuğunda sayaçlı bildirim zili, profil ve tema düğmeleri
- Durum renkleri ve grafikler açık/koyu temaya göre ayarlanır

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
| ![Satır içi doğrulama](docs/screenshots/10-dogrulama.png) | ![Bildirimler](docs/screenshots/11-bildirimler.png) |
| **Satır içi doğrulama** — hatalı alanlar işaretlenir, özet formun üstünde gösterilir | **Bildirim merkezi** — role göre bekleyen işler; tıklayınca ilgili kayıt açılır |
| ![Onay zinciri](docs/screenshots/13-onay-zinciri.png) | ![Hareket geçmişi](docs/screenshots/14-hareket-gecmisi.png) |
| **Çok seviyeli onay** — limit aşan talepte departman imzası alındı, genel müdür bekleniyor | **Hareket geçmişi** — kim, ne zaman, hangi alanı neden neye çevirdi |
| ![Bütçe yönetimi](docs/screenshots/16-butce-yonetimi.png) | ![Tedarikçi performansı](docs/screenshots/17-tedarikci-performansi.png) |
| **Bütçe yönetimi** — kullanım çubukları, dağılım ve birikimli harcama-bütçe grafiği | **Tedarikçi performansı** — otomatik puan, A–D notu, sipariş geçmişi, radar profil |
| ![Kayıt geçmişi](docs/screenshots/15-kayit-gecmisi.png) | ![Koyu tema bütçe](docs/screenshots/18-koyu-tema-butce.png) |
| **Kayıt zaman çizelgesi** — talebin ve imzalarının geçmişi | **Koyu tema** — grafikler ve durum renkleri temaya uyar |
| ![Profil](docs/screenshots/12-profil.png) | ![Excel'den alma](docs/screenshots/19-excel-ice-aktarma.png) |
| **Profilim** — hesap bilgileri ve parola değiştirme | **Excel'den alma** — önizleme: eklenecek, güncellenecek ve hatalı satırlar |
| ![Belge ekleri](docs/screenshots/20-belge-ekleri.png) | ![Yedekleme](docs/screenshots/21-yedekleme.png) |
| **Belge ekleri** — sürükle-bırak ile dosya ekleme, açma, kaydetme | **Yedekleme** — tek tıkla yedek, önceki yedeklerin listesi |
| ![Parola sıfırlama](docs/screenshots/22-personel-parola-sifirlama.png) | ![Zorunlu parola değişimi](docs/screenshots/26-zorunlu-parola.png) |
| **Parola sıfırlama** — yönetici geçici parola verir | **Zorunlu parola değişimi** — geçici parolayla girişte yeni parola istenir |
| ![Yapay zekaya sor](docs/screenshots/23-yapay-zekaya-sor.png) | ![Yapay zeka cevabı](docs/screenshots/24-yapay-zeka-cevap.png) |
| **Yapay Zekaya Sor** — doğal dille soru, örnek sorular | **Cevap** — gerçek verilere dayanır, kullanılan veriler listelenir |
| ![Veritabanı kurulumu](docs/screenshots/25-veritabani-kurulumu.png) | |
| **Veritabanı kurulumu** — ilk açılışta bağlantı ayarı ve testi | |
