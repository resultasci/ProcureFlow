using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using ProcureFlow.Business.Common;
using ProcureFlow.Business.Validation;
using ProcureFlow.DataAccess.Context;
using ProcureFlow.Entities.Catalog;
using ProcureFlow.Entities.Enums;
using ProcureFlow.Entities.Suppliers;

namespace ProcureFlow.Business.Import;

/// <summary>Dosya biçiminden bağımsız tablo: ilk satır başlıklar, sonrakiler veri (hücreler metin).</summary>
public sealed class ImportTable
{
    public ImportTable(IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<string?>> rows)
    {
        Headers = headers;
        Rows = rows;
    }

    public IReadOnlyList<string> Headers { get; }
    public IReadOnlyList<IReadOnlyList<string?>> Rows { get; }

    /// <summary>İlk satırı başlık kabul ederek tablo oluşturur.</summary>
    public static ImportTable FromRows(IEnumerable<IReadOnlyList<string?>> rows)
    {
        var all = rows.ToList();
        if (all.Count == 0) throw new BusinessRuleException("Dosya boş.");
        return new ImportTable(all[0].Select(h => h?.Trim() ?? string.Empty).ToList(), all.Skip(1).ToList());
    }
}

/// <summary>İçe aktarılabilecek bir sütun. Başlık eşleşmesi büyük/küçük harf, boşluk ve Türkçe karakterlere duyarsızdır.</summary>
public sealed record ImportColumn(string Header, bool Required, string Example, string Hint, params string[] Aliases);

public enum ImportAction { Eklenecek, Guncellenecek, DegisiklikYok, Hatali }

/// <summary>Önizlemedeki bir satır. Satır numarası Excel'deki satırdır (başlık 1. satır).</summary>
public sealed record ImportRow(int RowNumber, string Key, string Name, ImportAction Action, string? Message)
{
    public string ActionText => Action switch
    {
        ImportAction.Eklenecek => "Yeni kayıt",
        ImportAction.Guncellenecek => "Güncellenecek",
        ImportAction.DegisiklikYok => "Değişiklik yok",
        _ => "Hatalı"
    };
}

public sealed record ImportResult(IReadOnlyList<ImportRow> Rows, bool Committed)
{
    public int Added => Rows.Count(r => r.Action == ImportAction.Eklenecek);
    public int Updated => Rows.Count(r => r.Action == ImportAction.Guncellenecek);
    public int Unchanged => Rows.Count(r => r.Action == ImportAction.DegisiklikYok);
    public int Errors => Rows.Count(r => r.Action == ImportAction.Hatali);
    public int Applicable => Added + Updated;
}

/// <summary>
/// Ürün ve tedarikçi listelerini Excel'den toplu içe aktarır. Önce önizleme yapılır (hiçbir şey yazılmaz);
/// kullanıcı onaylarsa yalnızca geçerli satırlar tek seferde kaydedilir. Kayıt anahtarı ürün kodu ve
/// vergi numarasıdır: eşleşen kayıt güncellenir, olmayan eklenir. Boş bırakılan isteğe bağlı hücreler
/// mevcut değeri değiştirmez. Tüm değişiklikler denetim kaydına "kim, ne zaman" bilgisiyle düşer.
/// </summary>
public class CatalogImportService
{
    public static readonly IReadOnlyList<ImportColumn> ProductColumns =
    [
        new("Kod", true, "BLG-100", "Benzersiz ürün kodu; varsa güncellenir", "Ürün Kodu", "Stok Kodu"),
        new("Ad", true, "Kablosuz klavye", "Ürün adı", "Ürün Adı", "Ürün"),
        new("Kategori", true, "Bilgisayar ve Donanım", "Sistemde tanımlı kategori adı", "Kategori Adı"),
        new("Birim", false, "Adet", "Adet, Kilogram, Litre, Metre, Kutu, Paket", "Ölçü Birimi"),
        new("Tahmini Birim Fiyat", false, "450", "KDV hariç TL", "Birim Fiyat", "Fiyat"),
        new("Stok", false, "12", "Mevcut stok miktarı", "Stok Miktarı", "Miktar"),
        new("Minimum Stok", false, "5", "Bu seviyenin altında uyarı verilir", "Kritik Stok", "Min Stok"),
        new("Açıklama", false, "", "İsteğe bağlı", "Not")
    ];

    public static readonly IReadOnlyList<ImportColumn> SupplierColumns =
    [
        new("Firma Adı", true, "Örnek Teknoloji A.Ş.", "Ticari unvan", "Firma", "Tedarikçi", "Unvan"),
        new("Vergi No", true, "1234567890", "10 haneli vergi no veya 11 haneli T.C. kimlik no; varsa güncellenir", "Vergi Numarası", "VKN"),
        new("Yetkili", false, "Ayşe Demir", "İletişim kurulacak kişi", "Yetkili Kişi", "İlgili Kişi"),
        new("E-posta", false, "satis@ornek.com", "", "Eposta", "Mail"),
        new("Telefon", false, "0212 555 10 20", "", "Tel"),
        new("Şehir", false, "İstanbul", "", "İl"),
        new("Adres", false, "", ""),
        new("Puan", false, "4", "0–5 arası", "Tedarikçi Puanı"),
        new("Kategoriler", false, "Bilgisayar ve Donanım; Kırtasiye", "Noktalı virgülle ayrılmış kategori adları", "Kategori")
    ];

    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    private readonly ProcureFlowDbContext _db;
    private readonly UserSession _session;

    public CatalogImportService(ProcureFlowDbContext db, UserSession session)
    {
        _db = db;
        _session = session;
    }

    /// <summary>İçe aktarma yetkisi: satın alma uzmanı ve yönetici.</summary>
    public bool CanImport => _session.IsInRole(UserRole.SatinAlmaUzmani, UserRole.Yonetici);

    public async Task<ImportResult> ImportProductsAsync(ImportTable table, bool commit)
    {
        _session.RequireRole(UserRole.SatinAlmaUzmani, UserRole.Yonetici);
        var map = MapColumns(table, ProductColumns);
        var categories = await _db.Categories.ToListAsync();
        var products = commit
            ? await _db.Products.ToListAsync()
            : await _db.Products.AsNoTracking().ToListAsync();
        var byCode = products.GroupBy(p => Normalize(p.Code)).ToDictionary(g => g.Key, g => g.First());
        var seen = new HashSet<string>();
        var validator = new ProductValidator();
        var rows = new List<ImportRow>();

        foreach (var (cells, rowNumber) in DataRows(table))
        {
            string? Cell(string header) => map.TryGetValue(header, out var i) && i < cells.Count ? Clean(cells[i]) : null;
            var errors = new List<string>();
            var code = Cell("Kod") ?? string.Empty;
            var name = Cell("Ad");

            if (code.Length > 0 && !seen.Add(Normalize(code)))
            {
                rows.Add(new ImportRow(rowNumber, code, name ?? "", ImportAction.Hatali, "Bu kod dosyada birden fazla kez geçiyor."));
                continue;
            }
            byCode.TryGetValue(Normalize(code), out var existing);

            var draft = new Product
            {
                Code = code,
                Name = name ?? existing?.Name ?? string.Empty,
                Description = Cell("Açıklama") ?? existing?.Description,
                Unit = existing?.Unit ?? UnitType.Adet,
                EstimatedUnitPrice = existing?.EstimatedUnitPrice ?? 0,
                StockQuantity = existing?.StockQuantity ?? 0,
                MinimumStockLevel = existing?.MinimumStockLevel ?? 0,
                CategoryId = existing?.CategoryId ?? 0
            };

            if (Cell("Kategori") is { } categoryName)
            {
                var category = categories.FirstOrDefault(c => Normalize(c.Name) == Normalize(categoryName));
                if (category is null) errors.Add($"'{categoryName}' adlı kategori tanımlı değil.");
                else draft.CategoryId = category.Id;
            }
            if (Cell("Birim") is { } unit)
            {
                if (ParseUnit(unit) is { } u) draft.Unit = u;
                else errors.Add($"Birim '{unit}' tanınmadı (Adet, Kilogram, Litre, Metre, Kutu, Paket).");
            }
            ReadNumber(Cell("Tahmini Birim Fiyat"), "Tahmini birim fiyat", v => draft.EstimatedUnitPrice = v, errors);
            ReadNumber(Cell("Stok"), "Stok", v => draft.StockQuantity = v, errors);
            ReadNumber(Cell("Minimum Stok"), "Minimum stok", v => draft.MinimumStockLevel = v, errors);

            if (errors.Count == 0) errors.AddRange(validator.Validate(draft).Errors);
            if (errors.Count > 0)
            {
                rows.Add(new ImportRow(rowNumber, code, draft.Name, ImportAction.Hatali, string.Join(" ", errors)));
                continue;
            }

            if (existing is null)
            {
                rows.Add(new ImportRow(rowNumber, code, draft.Name, ImportAction.Eklenecek, null));
                if (commit) _db.Products.Add(draft);
                continue;
            }

            var changes = Diff(
                ("Ad", existing.Name, draft.Name),
                ("Açıklama", existing.Description, draft.Description),
                ("Kategori", categories.FirstOrDefault(c => c.Id == existing.CategoryId)?.Name, categories.First(c => c.Id == draft.CategoryId).Name),
                ("Birim", existing.Unit, draft.Unit),
                ("Fiyat", existing.EstimatedUnitPrice, draft.EstimatedUnitPrice),
                ("Stok", existing.StockQuantity, draft.StockQuantity),
                ("Min. stok", existing.MinimumStockLevel, draft.MinimumStockLevel));
            rows.Add(new ImportRow(rowNumber, code, draft.Name,
                changes.Count == 0 ? ImportAction.DegisiklikYok : ImportAction.Guncellenecek,
                changes.Count == 0 ? null : string.Join(", ", changes)));

            if (commit && changes.Count > 0)
            {
                existing.Name = draft.Name;
                existing.Description = draft.Description;
                existing.CategoryId = draft.CategoryId;
                existing.Unit = draft.Unit;
                existing.EstimatedUnitPrice = draft.EstimatedUnitPrice;
                existing.StockQuantity = draft.StockQuantity;
                existing.MinimumStockLevel = draft.MinimumStockLevel;
            }
        }

        return await FinishAsync(rows, commit);
    }

    public async Task<ImportResult> ImportSuppliersAsync(ImportTable table, bool commit)
    {
        _session.RequireRole(UserRole.SatinAlmaUzmani, UserRole.Yonetici);
        var map = MapColumns(table, SupplierColumns);
        var categories = await _db.Categories.ToListAsync();
        var query = _db.Suppliers.Include(s => s.Categories);
        var suppliers = commit ? await query.ToListAsync() : await query.AsNoTracking().ToListAsync();
        var byTax = suppliers.GroupBy(s => s.TaxNumber).ToDictionary(g => g.Key, g => g.First());
        var seen = new HashSet<string>();
        var validator = new SupplierValidator();
        var rows = new List<ImportRow>();

        foreach (var (cells, rowNumber) in DataRows(table))
        {
            string? Cell(string header) => map.TryGetValue(header, out var i) && i < cells.Count ? Clean(cells[i]) : null;
            var errors = new List<string>();
            var tax = NormalizeTaxNumber(Cell("Vergi No"));
            var name = Cell("Firma Adı");

            if (tax.Length > 0 && !seen.Add(tax))
            {
                rows.Add(new ImportRow(rowNumber, tax, name ?? "", ImportAction.Hatali, "Bu vergi numarası dosyada birden fazla kez geçiyor."));
                continue;
            }
            byTax.TryGetValue(tax, out var existing);

            var draft = new Supplier
            {
                TaxNumber = tax,
                CompanyName = name ?? existing?.CompanyName ?? string.Empty,
                ContactName = Cell("Yetkili") ?? existing?.ContactName,
                Email = Cell("E-posta") ?? existing?.Email,
                Phone = Cell("Telefon") ?? existing?.Phone,
                City = Cell("Şehir") ?? existing?.City,
                Address = Cell("Adres") ?? existing?.Address,
                IsActive = existing?.IsActive ?? true,
                Rating = existing?.Rating ?? 3m
            };

            ReadNumber(Cell("Puan"), "Puan", v =>
            {
                if (v is < Supplier.MinRating or > Supplier.MaxRating) errors.Add("Puan 0–5 arasında olmalıdır.");
                else draft.Rating = v;
            }, errors);

            List<Category>? selected = null;
            if (Cell("Kategoriler") is { } names)
            {
                selected = [];
                foreach (var part in names.Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    var category = categories.FirstOrDefault(c => Normalize(c.Name) == Normalize(part));
                    if (category is null) errors.Add($"'{part}' adlı kategori tanımlı değil.");
                    else if (!selected.Contains(category)) selected.Add(category);
                }
            }

            if (errors.Count == 0) errors.AddRange(validator.Validate(draft).Errors);
            if (errors.Count > 0)
            {
                rows.Add(new ImportRow(rowNumber, tax, draft.CompanyName, ImportAction.Hatali, string.Join(" ", errors)));
                continue;
            }

            if (existing is null)
            {
                rows.Add(new ImportRow(rowNumber, tax, draft.CompanyName, ImportAction.Eklenecek, null));
                if (commit)
                {
                    foreach (var c in selected ?? []) draft.Categories.Add(c);
                    _db.Suppliers.Add(draft);
                }
                continue;
            }

            var oldCategories = string.Join("; ", existing.Categories.Select(c => c.Name).Order());
            var newCategories = selected is null ? oldCategories : string.Join("; ", selected.Select(c => c.Name).Order());
            var changes = Diff(
                ("Firma adı", existing.CompanyName, draft.CompanyName),
                ("Yetkili", existing.ContactName, draft.ContactName),
                ("E-posta", existing.Email, draft.Email),
                ("Telefon", existing.Phone, draft.Phone),
                ("Şehir", existing.City, draft.City),
                ("Adres", existing.Address, draft.Address),
                ("Puan", existing.Rating, draft.Rating),
                ("Kategoriler", oldCategories, newCategories));
            rows.Add(new ImportRow(rowNumber, tax, draft.CompanyName,
                changes.Count == 0 ? ImportAction.DegisiklikYok : ImportAction.Guncellenecek,
                changes.Count == 0 ? null : string.Join(", ", changes)));

            if (commit && changes.Count > 0)
            {
                existing.CompanyName = draft.CompanyName;
                existing.ContactName = draft.ContactName;
                existing.Email = draft.Email;
                existing.Phone = draft.Phone;
                existing.City = draft.City;
                existing.Address = draft.Address;
                existing.Rating = draft.Rating;
                if (selected is not null && oldCategories != newCategories)
                {
                    existing.Categories.Clear();
                    foreach (var c in selected) existing.Categories.Add(c);
                }
            }
        }

        return await FinishAsync(rows, commit);
    }

    private async Task<ImportResult> FinishAsync(List<ImportRow> rows, bool commit)
    {
        if (rows.Count == 0) throw new BusinessRuleException("Dosyada başlık satırından sonra veri bulunamadı.");
        if (!commit) return new ImportResult(rows, false);
        try { await _db.SaveChangesAsync(); }
        catch
        {
            _db.ChangeTracker.Clear(); // yarım kalan eklemeler sonraki bir kaydetmede yazılmasın
            throw;
        }
        return new ImportResult(rows, commit);
    }

    // ---- yardımcılar ----

    /// <summary>Başlıkları sütun tanımlarıyla eşleştirir; zorunlu sütun eksikse hangilerinin eksik olduğunu söyler.</summary>
    public static Dictionary<string, int> MapColumns(ImportTable table, IReadOnlyList<ImportColumn> columns)
    {
        var map = new Dictionary<string, int>();
        for (var i = 0; i < table.Headers.Count; i++)
        {
            var header = Normalize(table.Headers[i]);
            if (header.Length == 0) continue;
            var column = columns.FirstOrDefault(c => Normalize(c.Header) == header || c.Aliases.Any(a => Normalize(a) == header));
            if (column is not null) map.TryAdd(column.Header, i);
        }

        var missing = columns.Where(c => c.Required && !map.ContainsKey(c.Header)).Select(c => c.Header).ToList();
        if (missing.Count > 0)
            throw new BusinessRuleException(
                $"Dosyada zorunlu sütun bulunamadı: {string.Join(", ", missing)}.\n" +
                "İlk satır sütun başlıkları olmalıdır; boş şablonu indirip onu doldurabilirsiniz.");
        return map;
    }

    private static IEnumerable<(IReadOnlyList<string?> Cells, int RowNumber)> DataRows(ImportTable table)
        => table.Rows.Select((r, i) => (r, i + 2)).Where(x => x.r.Any(c => !string.IsNullOrWhiteSpace(c)));

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>Karşılaştırma anahtarı: Türkçe karakterler sadeleştirilir, harf/rakam dışı her şey atılır.</summary>
    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        var sb = new StringBuilder(value.Length);
        foreach (var ch in value.Trim().ToLower(Tr))
        {
            var c = ch switch { 'ı' => 'i', 'ş' => 's', 'ğ' => 'g', 'ü' => 'u', 'ö' => 'o', 'ç' => 'c', 'â' => 'a', 'î' => 'i', 'û' => 'u', _ => ch };
            if (char.IsLetterOrDigit(c)) sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>Excel sayıya çevirdiğinde baştaki sıfırı düşen 10 haneli vergi numaralarını onarır.</summary>
    private static string NormalizeTaxNumber(string? value)
    {
        var digits = (value ?? string.Empty).Replace(" ", "");
        return digits.Length == 9 && digits.All(char.IsDigit) ? "0" + digits : digits;
    }

    private static UnitType? ParseUnit(string value) => Normalize(value) switch
    {
        "adet" or "ad" or "pcs" => UnitType.Adet,
        "kilogram" or "kg" => UnitType.Kilogram,
        "litre" or "lt" or "l" => UnitType.Litre,
        "metre" or "m" or "mt" => UnitType.Metre,
        "kutu" => UnitType.Kutu,
        "paket" or "pk" => UnitType.Paket,
        _ => null
    };

    /// <summary>"1.250,50" (Türkçe) ve "1250.50" biçimlerini kabul eder; virgül/noktadan sonuncusu ondalık ayıracıdır.</summary>
    public static decimal? ParseNumber(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var s = value.Replace("₺", "").Replace("TL", "", StringComparison.OrdinalIgnoreCase).Replace(" ", "").Trim();
        int comma = s.LastIndexOf(','), dot = s.LastIndexOf('.');
        if (comma > dot) s = s.Replace(".", "").Replace(',', '.');
        else if (comma >= 0) s = s.Replace(",", "");
        return decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : null;
    }

    private static void ReadNumber(string? value, string label, Action<decimal> apply, List<string> errors)
    {
        if (value is null) return;
        if (ParseNumber(value) is { } d) apply(d);
        else errors.Add($"{label} '{value}' sayı değil.");
    }

    private static List<string> Diff(params (string Label, object? Old, object? New)[] fields)
        => fields.Where(f => !Equals(f.Old is string os ? Clean(os) : f.Old, f.New is string ns ? Clean(ns) : f.New))
                 .Select(f => $"{f.Label}: {Show(f.Old)} → {Show(f.New)}").ToList();

    private static string Show(object? value) => value switch
    {
        null => "—",
        string s when string.IsNullOrWhiteSpace(s) => "—",
        decimal d => d.ToString("#,0.##", Tr),
        _ => value.ToString()!
    };
}
