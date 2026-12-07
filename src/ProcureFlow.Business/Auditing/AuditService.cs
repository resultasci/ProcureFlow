using Microsoft.EntityFrameworkCore;
using ProcureFlow.Business.Common;
using ProcureFlow.DataAccess.Context;
using ProcureFlow.Entities.Auditing;
using ProcureFlow.Entities.Enums;

namespace ProcureFlow.Business.Auditing;

/// <summary>Ekranda gösterilecek tek hareket satırı (alan ve varlık adları Türkçeleştirilmiş).</summary>
public sealed record AuditEntry(
    long Id,
    DateTime Timestamp,
    string UserName,
    AuditAction Action,
    string EntityType,
    string EntityTypeText,
    int EntityId,
    string? EntityLabel,
    string? Changes)
{
    public string ActionText => Action switch
    {
        AuditAction.Eklendi => "Eklendi",
        AuditAction.Guncellendi => "Güncellendi",
        AuditAction.Silindi => "Silindi",
        _ => Action.ToString()
    };
}

/// <summary>Hareket geçmişini sorgular: tüm sistem için (yönetici) ya da tek bir kaydın zaman çizelgesi olarak.</summary>
public class AuditService
{
    public static readonly IReadOnlyDictionary<string, string> EntityNames = new Dictionary<string, string>
    {
        ["PurchaseRequest"] = "Satın alma talebi",
        ["PurchaseRequestItem"] = "Talep kalemi",
        ["RequestApproval"] = "Onay imzası",
        ["Quotation"] = "Teklif",
        ["QuotationItem"] = "Teklif kalemi",
        ["PurchaseOrder"] = "Sipariş",
        ["PurchaseOrderItem"] = "Sipariş kalemi",
        ["Invoice"] = "Fatura",
        ["InvoiceItem"] = "Fatura kalemi",
        ["Product"] = "Ürün",
        ["Category"] = "Kategori",
        ["Supplier"] = "Tedarikçi",
        ["Department"] = "Departman",
        ["Employee"] = "Personel"
    };

    private static readonly IReadOnlyDictionary<string, string> FieldNames = new Dictionary<string, string>
    {
        ["Status"] = "Durum", ["Title"] = "Başlık", ["Description"] = "Açıklama", ["Name"] = "Ad", ["Code"] = "Kod",
        ["Quantity"] = "Miktar", ["ReceivedQuantity"] = "Teslim alınan", ["UnitPrice"] = "Birim fiyat", ["VatRate"] = "KDV oranı",
        ["DiscountRate"] = "İndirim oranı", ["EstimatedUnitPrice"] = "Tahmini fiyat", ["StockQuantity"] = "Stok",
        ["MinimumStockLevel"] = "Min. stok", ["NeededByDate"] = "İhtiyaç tarihi", ["ApprovedById"] = "Onaylayan",
        ["ApprovedAt"] = "Onay zamanı", ["RejectionReason"] = "Ret gerekçesi", ["AnnualBudget"] = "Yıllık bütçe",
        ["CompanyName"] = "Firma adı", ["Rating"] = "Puan", ["TaxNumber"] = "Vergi no", ["ContactName"] = "Yetkili",
        ["Email"] = "E-posta", ["Phone"] = "Telefon", ["Address"] = "Adres", ["City"] = "Şehir", ["Role"] = "Rol",
        ["IsActive"] = "Aktif", ["PasswordHash"] = "Parola", ["DepartmentId"] = "Departman", ["CategoryId"] = "Kategori",
        ["DueDate"] = "Vade", ["PaidAmount"] = "Ödenen", ["ExpectedDeliveryDate"] = "Beklenen teslim",
        ["ValidUntil"] = "Geçerlilik", ["DeliveryDays"] = "Teslim süresi", ["Notes"] = "Notlar", ["Note"] = "Not",
        ["FirstName"] = "Ad", ["LastName"] = "Soyad", ["Username"] = "Kullanıcı adı", ["ProductId"] = "Ürün",
        ["SupplierId"] = "Tedarikçi", ["DocumentDate"] = "Belge tarihi", ["Unit"] = "Birim", ["RequesterId"] = "Talep eden"
    };

    private readonly ProcureFlowDbContext _db;
    private readonly UserSession _session;

    public AuditService(ProcureFlowDbContext db, UserSession session)
    {
        _db = db;
        _session = session;
    }

    /// <summary>Tüm sistemin hareketleri; yalnızca yönetici görebilir.</summary>
    public async Task<List<AuditEntry>> GetLogAsync(DateTime from, DateTime to, string? entityType = null, int take = 2000)
    {
        _session.RequireRole(UserRole.Yonetici);
        var query = _db.AuditLogs.AsNoTracking().Where(a => a.Timestamp >= from && a.Timestamp < to);
        if (!string.IsNullOrEmpty(entityType))
            query = query.Where(a => a.EntityType == entityType);

        var logs = await query.OrderByDescending(a => a.Timestamp).ThenByDescending(a => a.Id).Take(take).ToListAsync();
        return await ToEntriesAsync(logs);
    }

    /// <summary>Bir kaydın ve alt kayıtlarının (kalem, imza) tüm geçmişi, en yeni üstte.</summary>
    public async Task<List<AuditEntry>> GetTimelineAsync(string entityType, int entityId)
    {
        _session.RequireUser();
        var logs = await _db.AuditLogs.AsNoTracking()
            .Where(a => (a.EntityType == entityType && a.EntityId == entityId)
                        || (a.ParentType == entityType && a.ParentId == entityId))
            .OrderByDescending(a => a.Timestamp).ThenByDescending(a => a.Id)
            .ToListAsync();
        return await ToEntriesAsync(logs);
    }

    public static string EntityText(string type) => EntityNames.TryGetValue(type, out var text) ? text : type;

    private async Task<List<AuditEntry>> ToEntriesAsync(List<AuditLog> logs)
    {
        var names = await LoadReferenceNamesAsync(logs);
        return logs.Select(log => new AuditEntry(
            log.Id, log.Timestamp, log.UserName, log.Action, log.EntityType, EntityText(log.EntityType),
            log.EntityId, log.EntityLabel, Translate(log.Changes, names))).ToList();
    }

    /// <summary>Yabancı anahtar alanları (ör. Onaylayan: 3) okunur adla gösterilsin diye ilgili adları toplu yükler.</summary>
    private async Task<Dictionary<string, Dictionary<int, string>>> LoadReferenceNamesAsync(List<AuditLog> logs)
    {
        var wanted = ReferenceFields.Keys.ToDictionary(f => f, _ => new HashSet<int>());
        foreach (var line in logs.Where(l => l.Changes is not null).SelectMany(l => l.Changes!.Split('\n')))
        {
            var colon = line.IndexOf(':');
            if (colon <= 0 || !wanted.TryGetValue(line[..colon], out var ids)) continue;
            foreach (var part in line[(colon + 1)..].Split('→'))
                if (int.TryParse(part.Trim(), out var id)) ids.Add(id);
        }

        var result = new Dictionary<string, Dictionary<int, string>>();
        foreach (var (field, ids) in wanted.Where(w => w.Value.Count > 0))
            result[field] = await ReferenceFields[field](_db, ids);
        return result;
    }

    private static readonly IReadOnlyDictionary<string, Func<ProcureFlowDbContext, HashSet<int>, Task<Dictionary<int, string>>>> ReferenceFields =
        new Dictionary<string, Func<ProcureFlowDbContext, HashSet<int>, Task<Dictionary<int, string>>>>
        {
            ["ApprovedById"] = EmployeeNames,
            ["RequesterId"] = EmployeeNames,
            ["DepartmentId"] = (db, ids) => db.Departments.IgnoreQueryFilters().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name),
            ["CategoryId"] = (db, ids) => db.Categories.IgnoreQueryFilters().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name),
            ["SupplierId"] = (db, ids) => db.Suppliers.IgnoreQueryFilters().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.CompanyName),
            ["ProductId"] = (db, ids) => db.Products.IgnoreQueryFilters().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Code + " " + x.Name)
        };

    private static Task<Dictionary<int, string>> EmployeeNames(ProcureFlowDbContext db, HashSet<int> ids)
        => db.Employees.IgnoreQueryFilters().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.FirstName + " " + x.LastName);

    /// <summary>"Status: A → B" satırlarındaki alan adlarını Türkçeye çevirir; durum ve kimlik değerlerini okunur yapar.</summary>
    internal static string? Translate(string? changes, IReadOnlyDictionary<string, Dictionary<int, string>>? names = null)
    {
        if (string.IsNullOrEmpty(changes)) return changes;
        return string.Join("\n", changes.Split('\n').Select(line =>
        {
            var colon = line.IndexOf(':');
            if (colon <= 0) return line;
            var field = line[..colon];
            var rest = line[(colon + 1)..];
            if (field == "Status") rest = HumanizeStatus(rest);
            if (names is not null && names.TryGetValue(field, out var map))
                rest = " " + string.Join(" → ", rest.Split('→').Select(p =>
                    int.TryParse(p.Trim(), out var id) && map.TryGetValue(id, out var name) ? name : p.Trim()));
            return (FieldNames.TryGetValue(field, out var text) ? text : field) + ":" + rest;
        }));
    }

    private static readonly IReadOnlyDictionary<string, string> StatusWords = new Dictionary<string, string>
    {
        ["Taslak"] = "Taslak", ["OnayBekliyor"] = "Onay bekliyor", ["Onaylandi"] = "Onaylandı", ["Reddedildi"] = "Reddedildi",
        ["TeklifAsamasinda"] = "Teklif aşamasında", ["SiparisVerildi"] = "Sipariş verildi", ["Tamamlandi"] = "Tamamlandı",
        ["IptalEdildi"] = "İptal edildi", ["TedarikciyeGonderildi"] = "Tedarikçiye gönderildi", ["KismenTeslimAlindi"] = "Kısmen teslim alındı",
        ["TeslimAlindi"] = "Teslim alındı", ["Odenmedi"] = "Ödenmedi", ["KismenOdendi"] = "Kısmen ödendi", ["Odendi"] = "Ödendi",
        ["Beklemede"] = "Beklemede", ["KabulEdildi"] = "Kabul edildi", ["SuresiDoldu"] = "Süresi doldu",
        ["Olusturuldu"] = "Oluşturuldu", ["Iptal"] = "İptal"
    };

    private static string HumanizeStatus(string text)
    {
        foreach (var (raw, nice) in StatusWords)
            text = System.Text.RegularExpressions.Regex.Replace(text, $@"\b{raw}\b", nice);
        return text;
    }
}
