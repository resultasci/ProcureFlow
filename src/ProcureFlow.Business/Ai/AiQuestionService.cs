using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ProcureFlow.Business.Common;
using ProcureFlow.Business.Services;
using ProcureFlow.DataAccess.Context;
using ProcureFlow.Entities.Enums;
using ProcureFlow.Entities.Requests;

namespace ProcureFlow.Business.Ai;

/// <summary>Yapay zekaya sorulan sorunun cevabı ve cevabın dayandığı veri sorguları (şeffaflık için).</summary>
public sealed record AiAnswer(string Question, string Answer, IReadOnlyList<string> UsedData);

/// <summary>Modelin seçebileceği hazır veri sorgusu. Tümü salt okunur ve kullanıcının rolüne göre süzülür.</summary>
public sealed record AiDataQuery(string Key, string Description, UserRole[] Roles);

/// <summary>
/// Doğal dille soru-cevap ("Bu yıl en çok hangi kategoriye harcadık?"). İki adımlıdır ve güvenlidir:
/// 1) Model, sorunun cevabı için hangi hazır sorguların gerektiğini seçer (SQL yazmaz, yalnızca listeden anahtar seçer).
/// 2) Uygulama bu sorguları kullanıcının yetkisi dahilinde çalıştırır; model yalnızca dönen verilere bakarak cevap yazar.
/// Böylece model veritabanına doğrudan erişemez, yetkisiz veri göremez; kişi adları gibi kişisel veriler hiç gönderilmez.
/// </summary>
public class AiQuestionService
{
    private static readonly CultureInfo Tr = new("tr-TR");
    private static readonly UserRole[] Everyone = [UserRole.Personel, UserRole.DepartmanYoneticisi, UserRole.SatinAlmaUzmani, UserRole.Yonetici];
    private static readonly UserRole[] Purchasing = [UserRole.SatinAlmaUzmani, UserRole.Yonetici];
    private static readonly UserRole[] Managers = [UserRole.DepartmanYoneticisi, UserRole.SatinAlmaUzmani, UserRole.Yonetici];

    /// <summary>Tek soruda çalıştırılabilecek en fazla sorgu (maliyet ve yanıt süresi için).</summary>
    public const int MaxQueries = 3;

    public static readonly IReadOnlyList<AiDataQuery> Catalog =
    [
        new("aylik_harcama", "Son 12 ayın aylık satın alma harcaması (fatura toplamları, KDV dahil)", Purchasing),
        new("kategori_harcama", "Ürün kategorisine göre toplam harcama", Purchasing),
        new("tedarikci_harcama", "En çok alım yapılan 10 tedarikçi ve fatura sayıları", Purchasing),
        new("departman_butce", "Bu yıl departman bütçeleri: bütçe, kullanılan, onay bekleyen, yıl sonu tahmini, durum", Managers),
        new("talep_durumlari", "Bu yılın satın alma taleplerinin duruma göre sayısı ve tutarı (yetki kapsamındaki talepler)", Everyone),
        new("bekleyen_talepler", "Onay bekleyen talepler: numara, başlık, departman, tutar, kaç gündür beklediği", Everyone),
        new("kritik_stok", "Stoğu minimum seviyenin altındaki ürünler", Everyone),
        new("geciken_siparisler", "Beklenen teslim tarihi geçmiş açık siparişler ve gecikme günleri", Purchasing),
        new("odenmemis_faturalar", "Ödenmemiş faturalar: tedarikçi, kalan tutar, vade, gecikme", Purchasing),
        new("tedarikci_performans", "Tedarikçi performans karnesi: puan, not, zamanında teslim, fiyat sapması, iptal oranı", Purchasing)
    ];

    private const string Rules =
        "Sen ProcureFlow kurumsal satın alma sisteminin veri asistanısın. Türkçe, kısa ve net cevap ver. " +
        "Yalnızca sana verilen verilere dayan; verilerde olmayan bir şeyi asla tahmin etme veya uydurma, eksikse bunu söyle. " +
        "Sayıları verideki gibi kullan, gerekiyorsa toplama/oran hesabını açıkça göster. Biçim için Markdown kullan: " +
        "'- ' maddeler ve önemli ifadeler için **kalın**. Tablo kullanma. Para birimi Türk lirasıdır (₺).";

    private readonly IAiTextGenerator _ai;
    private readonly ProcureFlowDbContext _db;
    private readonly DashboardService _dashboard;
    private readonly BudgetService _budget;
    private readonly SupplierPerformanceService _performance;
    private readonly UserSession _session;
    private readonly IDateTimeProvider _clock;

    public AiQuestionService(IAiTextGenerator ai, ProcureFlowDbContext db, DashboardService dashboard, BudgetService budget,
        SupplierPerformanceService performance, UserSession session, IDateTimeProvider clock)
    {
        _ai = ai;
        _db = db;
        _dashboard = dashboard;
        _budget = budget;
        _performance = performance;
        _session = session;
        _clock = clock;
    }

    public string ProviderName => _ai.ProviderName;
    public bool IsConfigured => _ai.IsConfigured;

    /// <summary>Oturumdaki kullanıcının erişebildiği sorgular.</summary>
    public IReadOnlyList<AiDataQuery> AvailableQueries
    {
        get
        {
            var role = _session.RequireUser().Role;
            return Catalog.Where(q => q.Roles.Contains(role)).ToList();
        }
    }

    /// <summary>Kullanıcının rolüne uygun örnek sorular (arayüzde tıklanabilir öneriler).</summary>
    public IReadOnlyList<string> ExampleQuestions => _session.RequireUser().Role switch
    {
        UserRole.SatinAlmaUzmani or UserRole.Yonetici =>
        [
            "Bu yıl en çok hangi kategoriye harcadık?",
            "Hangi tedarikçilerin teslimatları gecikiyor?",
            "Vadesi geçmiş faturalarımızın toplamı ne kadar?",
            "Bütçesini aşma riski olan departman var mı?"
        ],
        UserRole.DepartmanYoneticisi =>
        [
            "Departmanımın bütçesinden ne kadar kaldı?",
            "Onayımı bekleyen talepler hangileri?",
            "Bu yıl kaç talep reddedildi?"
        ],
        _ =>
        [
            "Taleplerimin durumu ne?",
            "Stoğu kritik seviyede olan ürünler hangileri?"
        ]
    };

    public async Task<AiAnswer> AskAsync(string question, CancellationToken ct = default)
    {
        _session.RequireUser();
        question = question.Trim();
        if (question.Length < 5) throw new BusinessRuleException("Lütfen sorunuzu biraz daha açık yazın.");
        if (question.Length > 500) throw new BusinessRuleException("Soru en fazla 500 karakter olabilir.");

        // 1) Sorgu seçimi: model yalnızca izinli anahtarlardan seçer.
        var available = AvailableQueries;
        var selection = await SelectQueriesAsync(question, available, ct);
        if (selection.Count == 0)
            return new AiAnswer(question,
                "Bu soruyu sistemdeki verilerle cevaplayamıyorum. Harcamalar, bütçeler, talepler, stok, siparişler, " +
                "faturalar ve tedarikçi performansı hakkında sorabilirsiniz.", []);

        // 2) Sorguları çalıştır ve cevabı yalnızca bu verilerle ürettir.
        var data = new StringBuilder();
        foreach (var query in selection)
        {
            data.AppendLine($"### {query.Description}");
            data.AppendLine(await RunAsync(query.Key, ct));
        }

        var prompt = $"Bugünün tarihi: {_clock.Today:dd.MM.yyyy}\nKullanıcının sorusu: {question}\n\nVeriler:\n{data}\n" +
                     "Görev: Soruyu yalnızca bu verilere dayanarak cevapla. Önce doğrudan cevabı bir-iki cümleyle ver, " +
                     "sonra gerekiyorsa en fazla 5 maddeyle ayrıntı ekle. En fazla 180 kelime.";
        var answer = await _ai.GenerateAsync(new AiPrompt(Rules, prompt, Temperature: 0.2), ct);
        return new AiAnswer(question, answer, selection.Select(q => q.Description).ToList());
    }

    private async Task<List<AiDataQuery>> SelectQueriesAsync(string question, IReadOnlyList<AiDataQuery> available, CancellationToken ct)
    {
        var catalog = string.Join("\n", available.Select(q => $"- {q.Key}: {q.Description}"));
        var prompt =
            $"Kullanıcının sorusu: {question}\n\nKullanılabilir veri sorguları:\n{catalog}\n\n" +
            $"Görev: Soruyu cevaplamak için gereken sorguların anahtarlarını seç (en fazla {MaxQueries}). " +
            "Soru bu verilerle cevaplanamıyorsa (ör. satın almayla ilgisiz, kişisel bilgi isteyen veya listede olmayan bir konu) boş liste döndür. " +
            "Yalnızca şu JSON biçiminde cevap ver: {\"queries\": [\"anahtar1\", \"anahtar2\"]}";
        var raw = await _ai.GenerateAsync(new AiPrompt(
            "Sen bir sorgu yönlendiricisisin. Yalnızca listedeki anahtarları kullan, kesinlikle SQL veya başka metin yazma.",
            prompt, JsonResponse: true, Temperature: 0), ct);

        try
        {
            using var doc = JsonDocument.Parse(StripCodeFence(raw));
            var keys = doc.RootElement.TryGetProperty("queries", out var arr) && arr.ValueKind == JsonValueKind.Array
                ? arr.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!).ToList()
                : [];
            // Model listede olmayan ya da yetkisiz bir anahtar uydurursa yok sayılır.
            return keys.Distinct().Select(k => available.FirstOrDefault(q => q.Key == k)).OfType<AiDataQuery>().Take(MaxQueries).ToList();
        }
        catch (JsonException)
        {
            throw new AiServiceException("Yapay zeka yanıtı anlaşılamadı; lütfen soruyu farklı ifade ederek yeniden deneyin.");
        }
    }

    /// <summary>Bir sorguyu yetki kapsamında çalıştırıp modele gidecek metni üretir. Kişi adları içermez.</summary>
    public async Task<string> RunAsync(string key, CancellationToken ct = default)
    {
        var user = _session.RequireUser();
        var query = Catalog.FirstOrDefault(q => q.Key == key) ?? throw new BusinessRuleException($"Bilinmeyen sorgu: {key}");
        if (!query.Roles.Contains(user.Role)) throw new BusinessRuleException("Bu veriyi görme yetkiniz yok.");
        var today = _clock.Today;
        var sb = new StringBuilder();

        switch (key)
        {
            case "aylik_harcama":
                foreach (var m in await _dashboard.GetMonthlySpendAsync(12)) sb.AppendLine($"- {m.Label}: {Money(m.Amount)}");
                break;
            case "kategori_harcama":
                foreach (var c in await _dashboard.GetSpendByCategoryAsync()) sb.AppendLine($"- {c.Category}: {Money(c.Amount)}");
                break;
            case "tedarikci_harcama":
                foreach (var s in await _dashboard.GetTopSuppliersAsync(10)) sb.AppendLine($"- {s.Supplier}: {Money(s.Amount)} ({s.InvoiceCount} fatura)");
                break;
            case "departman_butce":
                foreach (var b in await _budget.GetReportAsync(today.Year))
                    sb.AppendLine($"- {b.Department}: bütçe {Money(b.Budget)}, kullanılan {Money(b.Committed)} (%{b.UsagePercent:0.#}), " +
                                  $"onay bekleyen {Money(b.Pending)}, kalan {Money(b.Remaining)}, onaylanırsa %{b.ProjectedPercent:0.#}, " +
                                  $"yıl sonu tahmini %{b.ForecastPercent:0.#}, durum: {b.LevelText}");
                break;
            case "talep_durumlari":
            {
                var requests = await ScopedRequests().Where(r => r.RequestDate.Year == today.Year).ToListAsync(ct);
                foreach (var g in requests.GroupBy(r => r.Status).OrderBy(g => g.Key))
                    sb.AppendLine($"- {StatusText(g.Key)}: {g.Count()} talep, {Money(g.Sum(r => r.EstimatedTotal))}");
                if (requests.Count == 0) sb.AppendLine("- Bu yıl talep yok.");
                break;
            }
            case "bekleyen_talepler":
            {
                var pending = await ScopedRequests().Where(r => r.Status == RequestStatus.OnayBekliyor).ToListAsync(ct);
                foreach (var r in pending.OrderBy(r => r.RequestDate))
                    sb.AppendLine($"- {r.RequestNo} \"{r.Title}\" · {r.Department.Name} · {Money(r.EstimatedTotal)} · {(today - r.RequestDate.Date).Days} gündür bekliyor");
                if (pending.Count == 0) sb.AppendLine("- Onay bekleyen talep yok.");
                break;
            }
            case "kritik_stok":
            {
                var products = await _db.Products.AsNoTracking().Where(p => p.StockQuantity < p.MinimumStockLevel)
                    .OrderBy(p => p.StockQuantity - p.MinimumStockLevel).Take(25).ToListAsync(ct);
                foreach (var p in products) sb.AppendLine($"- {p.Code} {p.Name}: stok {Num(p.StockQuantity)}, minimum {Num(p.MinimumStockLevel)}");
                if (products.Count == 0) sb.AppendLine("- Kritik stokta ürün yok.");
                break;
            }
            case "geciken_siparisler":
            {
                var orders = await _db.PurchaseOrders.AsNoTracking().Include(o => o.Supplier).Include(o => o.Items)
                    .Where(o => (o.Status == OrderStatus.TedarikciyeGonderildi || o.Status == OrderStatus.KismenTeslimAlindi)
                                && o.ExpectedDeliveryDate != null && o.ExpectedDeliveryDate < today)
                    .ToListAsync(ct);
                foreach (var o in orders.OrderBy(o => o.ExpectedDeliveryDate))
                    sb.AppendLine($"- {o.DocumentNo} · {o.Supplier.CompanyName} · {Money(o.GrandTotal)} · {(today - o.ExpectedDeliveryDate!.Value.Date).Days} gün gecikmede");
                if (orders.Count == 0) sb.AppendLine("- Geciken sipariş yok.");
                break;
            }
            case "odenmemis_faturalar":
            {
                var invoices = await _db.Invoices.AsNoTracking().Include(i => i.Supplier).Include(i => i.Items)
                    .Where(i => i.Status != InvoiceStatus.Odendi && i.Status != InvoiceStatus.Iptal).ToListAsync(ct);
                foreach (var i in invoices.OrderBy(i => i.DueDate))
                {
                    var late = (today - i.DueDate.Date).Days;
                    sb.AppendLine($"- {i.DocumentNo} · {i.Supplier.CompanyName} · kalan {Money(i.RemainingAmount)} · vade {i.DueDate:dd.MM.yyyy}" +
                                  (late > 0 ? $" ({late} gün gecikmiş)" : ""));
                }
                sb.AppendLine(invoices.Count == 0 ? "- Ödenmemiş fatura yok." : $"Toplam kalan: {Money(invoices.Sum(i => i.RemainingAmount))}");
                break;
            }
            case "tedarikci_performans":
                foreach (var s in await _performance.GetScorecardAsync())
                    sb.AppendLine(s.Score is null
                        ? $"- {s.Supplier}: yeterli veri yok ({s.OrderCount} sipariş)"
                        : $"- {s.Supplier}: puan {s.Score:0.0} ({s.Grade}), zamanında teslim %{s.OnTimeRate:0.#}, " +
                          $"fiyat sapması %{s.PriceDeviationPercent:0.#}, iptal %{s.CancelRate:0.#}, {s.OrderCount} sipariş");
                break;
        }
        return sb.ToString();
    }

    /// <summary>Personel yalnızca kendi taleplerini, departman yöneticisi kendi departmanınınkileri, diğerleri hepsini görür.</summary>
    private IQueryable<PurchaseRequest> ScopedRequests()
    {
        var user = _session.RequireUser();
        var q = _db.PurchaseRequests.AsNoTracking().Include(r => r.Department).Include(r => r.Items).ThenInclude(i => i.Product).AsQueryable();
        return user.Role switch
        {
            UserRole.Personel => q.Where(r => r.RequesterId == user.Id),
            UserRole.DepartmanYoneticisi => q.Where(r => r.DepartmentId == user.DepartmentId),
            _ => q
        };
    }

    private static string StatusText(RequestStatus s) => s switch
    {
        RequestStatus.Taslak => "Taslak",
        RequestStatus.OnayBekliyor => "Onay bekliyor",
        RequestStatus.Onaylandi => "Onaylandı",
        RequestStatus.Reddedildi => "Reddedildi",
        RequestStatus.TeklifAsamasinda => "Teklif aşamasında",
        RequestStatus.SiparisVerildi => "Sipariş verildi",
        RequestStatus.Tamamlandi => "Tamamlandı",
        RequestStatus.IptalEdildi => "İptal edildi",
        _ => s.ToString()
    };

    private static string Money(decimal value) => value.ToString("N2", Tr) + " ₺";
    private static string Num(decimal value) => value.ToString("0.###", Tr);

    private static string StripCodeFence(string text)
    {
        text = text.Trim();
        if (!text.StartsWith("```")) return text;
        var start = text.IndexOf('\n');
        var end = text.LastIndexOf("```", StringComparison.Ordinal);
        return start >= 0 && end > start ? text[(start + 1)..end].Trim() : text;
    }
}
