using ProcureFlow.Entities.Documents;
using ProcureFlow.Entities.Requests;

namespace ProcureFlow.Business.Validation;

public sealed class PurchaseRequestValidator : ValidatorBase<PurchaseRequest>
{
    protected override void DefineRules(PurchaseRequest r)
    {
        Required(r.Title, "Talep başlığı");
        MaxLength(r.Title, 200, "Talep başlığı");
        MaxLength(r.Description, 1000, "Açıklama");

        if (r.NeededByDate is { } needed && needed.Date < r.RequestDate.Date)
            Error("İhtiyaç tarihi talep tarihinden önce olamaz.");

        if (r.Items.Count == 0)
            Error("Talep en az bir ürün kalemi içermelidir.");

        foreach (var item in r.Items)
        {
            if (item.ProductId <= 0) Error("Her kalemde ürün seçilmelidir.");
            if (item.Quantity <= 0) Error("Kalem miktarları sıfırdan büyük olmalıdır.");
        }

        if (r.Items.GroupBy(i => i.ProductId).Any(g => g.Count() > 1))
            Error("Aynı ürün talepte birden fazla kez yer alamaz; miktarı artırın.");
    }
}

/// <summary>Teklif, sipariş ve fatura için ortak generic doğrulayıcı.</summary>
public class CommercialDocumentValidator<TDocument, TItem> : ValidatorBase<TDocument>
    where TDocument : CommercialDocument<TItem>
    where TItem : LineItem
{
    protected override void DefineRules(TDocument d)
    {
        MustSelect(d.SupplierId, "Tedarikçi");

        if (d.Items.Count == 0)
            Error($"{d.DocumentTypeName} en az bir kalem içermelidir.");

        foreach (var item in d.Items)
        {
            if (item.ProductId <= 0) Error("Her kalemde ürün seçilmelidir.");
            if (item.Quantity <= 0) Error("Kalem miktarları sıfırdan büyük olmalıdır.");
            if (item.UnitPrice < 0) Error("Birim fiyat negatif olamaz.");
            if (item.VatRate is < 0 or > 100) Error("KDV oranı 0 ile 100 arasında olmalıdır.");
        }

        DefineDocumentRules(d);
    }

    /// <summary>Belge türüne özgü ek kurallar için genişletme noktası.</summary>
    protected virtual void DefineDocumentRules(TDocument document) { }
}

public sealed class QuotationValidator : CommercialDocumentValidator<Quotation, QuotationItem>
{
    protected override void DefineDocumentRules(Quotation q)
    {
        MustSelect(q.PurchaseRequestId, "Satın alma talebi");
        if (q.ValidUntil.Date < q.DocumentDate.Date)
            Error("Teklif geçerlilik tarihi teklif tarihinden önce olamaz.");
        if (q.DeliveryDays < 0)
            Error("Teslim süresi negatif olamaz.");
        foreach (var item in q.Items)
            InRange(item.SupplierDiscountRate, 0, 100, "İskonto oranı");
    }
}
