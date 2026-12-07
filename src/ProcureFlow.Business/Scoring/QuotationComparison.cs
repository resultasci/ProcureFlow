using ProcureFlow.Entities.Documents;

namespace ProcureFlow.Business.Scoring;

/// <summary>Bir teklifin karşılaştırma tablosundaki satırı.</summary>
public sealed record QuotationComparison(
    Quotation Quotation,
    decimal GrandTotal,
    int DeliveryDays,
    decimal SupplierRating,
    double PriceScore,
    double DeliveryScore,
    double RatingScore,
    double TotalScore)
{
    public string SupplierName => Quotation.Supplier?.CompanyName ?? string.Empty;
    public bool IsBestPrice { get; init; }
    public bool IsRecommended { get; init; }
}
