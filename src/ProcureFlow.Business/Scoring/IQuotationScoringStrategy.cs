using ProcureFlow.Entities.Documents;

namespace ProcureFlow.Business.Scoring;

/// <summary>
/// Teklifleri puanlama stratejisi (Strategy deseni). Farklı satın alma politikaları
/// (ör. "en ucuz", "en hızlı", "ağırlıklı") ayrı sınıflar olarak eklenebilir.
/// </summary>
public interface IQuotationScoringStrategy
{
    string Name { get; }
    IReadOnlyList<QuotationComparison> Score(IReadOnlyCollection<Quotation> quotations);
}
