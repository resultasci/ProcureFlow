using Microsoft.EntityFrameworkCore;
using ProcureFlow.Business.Common;
using ProcureFlow.DataAccess.Context;
using ProcureFlow.Entities.Enums;

namespace ProcureFlow.Business.Services;

/// <summary>Otomatik puandaki ağırlıklar (toplamı 1). Teslim zamanlaması en belirleyici ölçüttür.</summary>
public sealed record PerformanceWeights(decimal OnTime = 0.45m, decimal Price = 0.25m, decimal Reliability = 0.30m)
{
    public static readonly PerformanceWeights Default = new();
}

/// <summary>Bir tedarikçinin seçilen dönemdeki performans karnesi.</summary>
public sealed record SupplierScore(
    int SupplierId,
    string Supplier,
    string? City,
    decimal CurrentRating,
    int OrderCount,
    int MeasuredDeliveries,
    int OnTimeDeliveries,
    int LateOpenOrders,
    int CancelledOrders,
    decimal Spend,
    decimal? AverageDelayDays,
    decimal? PriceDeviationPercent,
    int QuotationCount,
    int WonQuotations,
    decimal? Score)
{
    /// <summary>Otomatik puan için en az bu kadar sipariş (iptaller dahil) ve en az bir ölçülebilir teslimat gerekir.</summary>
    public const int MinimumOrders = 2;

    public bool HasEnoughData => OrderCount >= MinimumOrders && MeasuredDeliveries + LateOpenOrders >= 1;

    /// <summary>Zamanında teslim oranı (%); süresi geçmiş açık siparişler geç sayılır.</summary>
    public decimal? OnTimeRate => MeasuredDeliveries + LateOpenOrders == 0
        ? null
        : Math.Round(OnTimeDeliveries * 100m / (MeasuredDeliveries + LateOpenOrders), 1);

    public decimal CancelRate => OrderCount == 0 ? 0 : Math.Round(CancelledOrders * 100m / OrderCount, 1);
    public decimal? WinRate => QuotationCount == 0 ? null : Math.Round(WonQuotations * 100m / QuotationCount, 1);

    /// <summary>A (≥4,5) · B (≥3,5) · C (≥2,5) · D; veri yetersizse "—".</summary>
    public string Grade => Score switch
    {
        null => "—",
        >= 4.5m => "A",
        >= 3.5m => "B",
        >= 2.5m => "C",
        _ => "D"
    };

    public decimal? RatingChange => Score is { } s ? s - CurrentRating : null;
}

/// <summary>
/// Tedarikçi performans karnesi: zamanında teslim oranı, piyasa ortalamasına göre fiyat sapması,
/// iptal oranı ve teklif kazanma oranı. Bunlardan 0–5 arası otomatik puan hesaplanır; uygulanırsa
/// tedarikçi puanı güncellenir ve teklif karşılaştırmadaki puan kriteri bu değeri kullanır.
/// </summary>
public class SupplierPerformanceService
{
    private readonly ProcureFlowDbContext _db;
    private readonly UserSession _session;
    private readonly IDateTimeProvider _clock;

    public SupplierPerformanceService(ProcureFlowDbContext db, UserSession session, IDateTimeProvider clock)
    {
        _db = db;
        _session = session;
        _clock = clock;
    }

    public async Task<List<SupplierScore>> GetScorecardAsync(DateTime? from = null, PerformanceWeights? weights = null)
    {
        _session.RequireUser();
        weights ??= PerformanceWeights.Default;
        var start = from ?? DateTime.MinValue;
        var today = _clock.Today;

        var suppliers = await _db.Suppliers.AsNoTracking().ToListAsync();
        var orders = await _db.PurchaseOrders.AsNoTracking().Include(o => o.Items)
            .Where(o => o.DocumentDate >= start).ToListAsync();
        var quotations = await _db.Quotations.AsNoTracking().Include(q => q.Items)
            .Where(q => q.DocumentDate >= start).ToListAsync();

        // Piyasa ortalaması: dönemdeki tüm tekliflerde ürün başına indirimli birim fiyat ortalaması.
        var marketPrice = quotations.SelectMany(q => q.Items)
            .Where(i => i.Quantity > 0)
            .GroupBy(i => i.ProductId)
            .ToDictionary(g => g.Key, g => g.Average(i => i.NetAmount / i.Quantity));

        return suppliers.Select(s =>
        {
            var own = orders.Where(o => o.SupplierId == s.Id).ToList();
            var active = own.Where(o => o.Status != OrderStatus.IptalEdildi).ToList();
            var delivered = active.Where(o => o.DeliveredAt is not null && o.ExpectedDeliveryDate is not null).ToList();
            var delays = delivered.Select(o => (decimal)(o.DeliveredAt!.Value.Date - o.ExpectedDeliveryDate!.Value.Date).TotalDays).ToList();
            var onTime = delays.Count(d => d <= 0);
            var lateOpen = active.Count(o => o.Status is OrderStatus.TedarikciyeGonderildi or OrderStatus.KismenTeslimAlindi
                                             && o.ExpectedDeliveryDate is { } e && e.Date < today);

            decimal? deviation = null;
            var priced = active.SelectMany(o => o.Items).Where(i => i.Quantity > 0 && marketPrice.ContainsKey(i.ProductId)).ToList();
            var marketTotal = priced.Sum(i => marketPrice[i.ProductId] * i.Quantity);
            if (marketTotal > 0)
                deviation = Math.Round((priced.Sum(i => i.NetAmount) - marketTotal) / marketTotal * 100m, 1);

            var ownQuotes = quotations.Where(q => q.SupplierId == s.Id).ToList();
            var score = new SupplierScore(
                s.Id, s.CompanyName, s.City, s.Rating,
                own.Count, delivered.Count, onTime, lateOpen, own.Count - active.Count,
                active.Sum(o => o.SubTotal),
                delays.Count == 0 ? null : Math.Round(delays.Average(), 1),
                deviation,
                ownQuotes.Count, ownQuotes.Count(q => q.Status == QuotationStatus.KabulEdildi),
                null);
            return score with { Score = CalculateScore(score, weights) };
        })
        .OrderByDescending(s => s.Score ?? -1).ThenBy(s => s.Supplier)
        .ToList();
    }

    /// <summary>Az veriyle uç puanları önlemek için oranlar, bu kadar "sanal" siparişlik ön kabule doğru çekilir.</summary>
    public const decimal PriorWeight = 2m;
    /// <summary>Ön kabul: zamanında teslim %80, iptal %5 (sektör için makul bir başlangıç).</summary>
    public const decimal PriorOnTime = 0.80m, PriorCancel = 0.05m;

    /// <summary>
    /// 0–5 arası puan. Bileşenler: zamanında teslim, fiyat (piyasa ortalamasında 0,75; %10 ucuzsa 1; %30 pahalıysa 0)
    /// ve güvenilirlik (1 − iptal oranı). Teslim ve iptal oranları Bayes düzeltmesiyle hesaplanır:
    /// (gözlenen + ön kabul × 2) / (sipariş + 2). Böylece tek bir teslimat tedarikçiyi en üste ya da en alta taşıyamaz.
    /// </summary>
    public static decimal? CalculateScore(SupplierScore s, PerformanceWeights weights)
    {
        if (!s.HasEnoughData) return null;

        var deliveries = s.MeasuredDeliveries + s.LateOpenOrders;
        var onTime = (s.OnTimeDeliveries + PriorOnTime * PriorWeight) / (deliveries + PriorWeight);
        var price = s.PriceDeviationPercent is { } dev ? Math.Clamp(0.75m - dev / 100m * 2.5m, 0m, 1m) : 0.75m;
        var reliability = 1m - (s.CancelledOrders + PriorCancel * PriorWeight) / (s.OrderCount + PriorWeight);

        var total = weights.OnTime * onTime + weights.Price * price + weights.Reliability * reliability;
        return Math.Round(Math.Clamp(total * 5m, 0m, 5m), 1);
    }

    /// <summary>Teslimat geçmişi olan siparişler (detay tablosu için), en yeni üstte.</summary>
    public async Task<List<SupplierOrderLine>> GetOrdersAsync(int supplierId, DateTime? from = null)
    {
        _session.RequireUser();
        var start = from ?? DateTime.MinValue;
        var today = _clock.Today;
        var orders = await _db.PurchaseOrders.AsNoTracking().Include(o => o.Items)
            .Where(o => o.SupplierId == supplierId && o.DocumentDate >= start)
            .OrderByDescending(o => o.DocumentDate).ToListAsync();

        return orders.Select(o => new SupplierOrderLine(
            o.Id, o.DocumentNo, o.DocumentDate, o.ExpectedDeliveryDate, o.DeliveredAt, o.Status, o.SubTotal,
            o.DeliveredAt is { } d && o.ExpectedDeliveryDate is { } e ? (int)(d.Date - e.Date).TotalDays
            : o.Status is OrderStatus.TedarikciyeGonderildi or OrderStatus.KismenTeslimAlindi && o.ExpectedDeliveryDate is { } e2 && e2.Date < today
                ? (int)(today - e2.Date).TotalDays
                : null)).ToList();
    }

    /// <summary>Yeterli verisi olan tedarikçilerin puanını hesaplanan değerle günceller; güncellenen sayısını döner.</summary>
    public async Task<int> ApplyScoresAsync(DateTime? from = null)
    {
        _session.RequireRole(UserRole.SatinAlmaUzmani, UserRole.Yonetici);
        var scores = (await GetScorecardAsync(from)).Where(s => s.Score is not null).ToDictionary(s => s.SupplierId, s => s.Score!.Value);

        var suppliers = await _db.Suppliers.Where(s => scores.Keys.Contains(s.Id)).ToListAsync();
        var changed = 0;
        foreach (var supplier in suppliers.Where(s => s.Rating != scores[s.Id]))
        {
            supplier.Rating = scores[supplier.Id];
            changed++;
        }
        await _db.SaveChangesAsync();
        return changed;
    }
}

public sealed record SupplierOrderLine(
    int OrderId, string DocumentNo, DateTime DocumentDate, DateTime? ExpectedDeliveryDate, DateTime? DeliveredAt,
    OrderStatus Status, decimal Amount, int? DelayDays);
