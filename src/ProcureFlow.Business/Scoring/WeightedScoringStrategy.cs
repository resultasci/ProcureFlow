using ProcureFlow.Entities.Documents;

namespace ProcureFlow.Business.Scoring;

/// <summary>
/// Fiyat, teslim süresi ve tedarikçi puanını ağırlıklandırarak 0-100 arası skor üretir.
/// Varsayılan ağırlıklar: fiyat %60, teslim süresi %25, tedarikçi puanı %15.
/// </summary>
public class WeightedScoringStrategy : IQuotationScoringStrategy
{
    public double PriceWeight { get; }
    public double DeliveryWeight { get; }
    public double RatingWeight { get; }

    public WeightedScoringStrategy(double priceWeight = 0.60, double deliveryWeight = 0.25, double ratingWeight = 0.15)
    {
        if (priceWeight < 0 || deliveryWeight < 0 || ratingWeight < 0)
            throw new ArgumentException("Ağırlıklar negatif olamaz.");

        var sum = priceWeight + deliveryWeight + ratingWeight;
        if (Math.Abs(sum - 1.0) > 0.0001)
            throw new ArgumentException("Ağırlıkların toplamı 1 olmalıdır.");

        PriceWeight = priceWeight;
        DeliveryWeight = deliveryWeight;
        RatingWeight = ratingWeight;
    }

    public virtual string Name => "Ağırlıklı (Fiyat / Teslim / Puan)";

    public IReadOnlyList<QuotationComparison> Score(IReadOnlyCollection<Quotation> quotations)
    {
        if (quotations.Count == 0)
            return Array.Empty<QuotationComparison>();

        var positivePrices = quotations.Select(q => q.GrandTotal).Where(p => p > 0).ToList();
        var minPrice = positivePrices.Count > 0 ? positivePrices.Min() : 0m;
        var minDays = quotations.Min(q => Math.Max(0, q.DeliveryDays));

        var rows = quotations.Select(q =>
        {
            var price = q.GrandTotal;
            var rating = q.Supplier?.Rating ?? 0m;

            // En düşük fiyat 1 puan alır; diğerleri en düşük fiyata oranla azalır.
            var priceScore = price <= 0 ? 1.0 : (double)(minPrice / price);
            // Teslim süresi 0 gün olabileceği için +1 ile oranlanır.
            var deliveryScore = (minDays + 1.0) / (Math.Max(0, q.DeliveryDays) + 1.0);
            var ratingScore = (double)(rating / 5m);

            var total = 100 * (PriceWeight * priceScore + DeliveryWeight * deliveryScore + RatingWeight * ratingScore);

            return new QuotationComparison(q, price, q.DeliveryDays, rating,
                Math.Round(priceScore * 100, 1), Math.Round(deliveryScore * 100, 1), Math.Round(ratingScore * 100, 1),
                Math.Round(total, 1));
        }).ToList();

        var bestScore = rows.Max(r => r.TotalScore);
        var bestPrice = rows.Min(r => r.GrandTotal);

        return rows
            .Select(r => r with { IsBestPrice = r.GrandTotal == bestPrice, IsRecommended = r.TotalScore == bestScore })
            .OrderByDescending(r => r.TotalScore)
            .ThenBy(r => r.GrandTotal)
            .ToList();
    }
}

/// <summary>Yalnızca fiyata bakan strateji (acil olmayan, maliyet odaklı alımlar için).</summary>
public sealed class LowestPriceScoringStrategy : WeightedScoringStrategy
{
    public LowestPriceScoringStrategy() : base(1.0, 0.0, 0.0) { }
    public override string Name => "En Düşük Fiyat";
}

/// <summary>Teslim süresini öne çıkaran strateji (acil ihtiyaçlar için).</summary>
public sealed class FastestDeliveryScoringStrategy : WeightedScoringStrategy
{
    public FastestDeliveryScoringStrategy() : base(0.30, 0.60, 0.10) { }
    public override string Name => "Hızlı Teslimat Öncelikli";
}
