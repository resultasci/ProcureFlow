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
| Arayüz | `IAuditable`, `ISoftDeletable`, `IRepository<T>` |
| Generic yapılar | `CommercialDocument<TItem>`, `Repository<T>`, `CommercialDocumentConfiguration<TDoc, TItem>` |
| Kapsülleme | `Supplier.Rating` (0–5 doğrulaması), `Person.Email` (normalize) |

## Testler

```powershell
dotnet test
```

## Kurulum

_Proje tamamlandığında eklenecek._
