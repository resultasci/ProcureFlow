using ProcureFlow.Entities.Documents;

namespace ProcureFlow.Business.Numbering;

public interface IDocumentNumberGenerator
{
    /// <summary>Satın alma talebi numarası üretir, ör. "TLP-2026-0007".</summary>
    Task<string> NextRequestNoAsync();

    /// <summary>Belge türünün önekine göre numara üretir, ör. "TKL-2026-0012".</summary>
    Task<string> NextDocumentNoAsync<TDocument, TItem>()
        where TDocument : CommercialDocument<TItem>, new()
        where TItem : LineItem;
}
