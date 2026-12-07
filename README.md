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

## Kurulum

_Proje tamamlandığında eklenecek._
