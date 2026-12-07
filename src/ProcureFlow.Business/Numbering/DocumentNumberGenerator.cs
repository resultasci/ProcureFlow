using Microsoft.EntityFrameworkCore;
using ProcureFlow.Business.Common;
using ProcureFlow.DataAccess.Context;
using ProcureFlow.Entities.Documents;

namespace ProcureFlow.Business.Numbering;

/// <summary>Yıla göre sıfırlanan, "ÖNEK-YIL-SIRA" biçiminde belge numarası üretir.</summary>
public sealed class DocumentNumberGenerator : IDocumentNumberGenerator
{
    public const string RequestPrefix = "TLP";

    private readonly ProcureFlowDbContext _context;
    private readonly IDateTimeProvider _clock;

    public DocumentNumberGenerator(ProcureFlowDbContext context, IDateTimeProvider clock)
    {
        _context = context;
        _clock = clock;
    }

    public async Task<string> NextRequestNoAsync()
    {
        var prefix = BuildPrefix(RequestPrefix);
        var existing = await _context.PurchaseRequests.IgnoreQueryFilters()
            .Where(r => r.RequestNo.StartsWith(prefix))
            .Select(r => r.RequestNo)
            .ToListAsync();

        return Format(prefix, NextSequence(existing, prefix) + PendingCount(prefix, () =>
            _context.ChangeTracker.Entries<ProcureFlow.Entities.Requests.PurchaseRequest>()
                .Where(e => e.State == EntityState.Added).Select(e => e.Entity.RequestNo)));
    }

    public async Task<string> NextDocumentNoAsync<TDocument, TItem>()
        where TDocument : CommercialDocument<TItem>, new()
        where TItem : LineItem
    {
        // Önek, belge sınıfının kendisinden okunur (çok biçimlilik): TKL, SIP, FTR...
        var prefix = BuildPrefix(new TDocument().DocumentPrefix);
        var existing = await _context.Set<TDocument>().IgnoreQueryFilters()
            .Where(d => d.DocumentNo.StartsWith(prefix))
            .Select(d => d.DocumentNo)
            .ToListAsync();

        return Format(prefix, NextSequence(existing, prefix) + PendingCount(prefix, () =>
            _context.ChangeTracker.Entries<TDocument>()
                .Where(e => e.State == EntityState.Added).Select(e => e.Entity.DocumentNo)));
    }

    private string BuildPrefix(string code) => $"{code}-{_clock.Today.Year}-";

    private static string Format(string prefix, int sequence) => $"{prefix}{sequence:0000}";

    private static int NextSequence(IEnumerable<string> numbers, string prefix)
    {
        var max = numbers
            .Select(n => int.TryParse(n[prefix.Length..], out var seq) ? seq : 0)
            .DefaultIfEmpty(0)
            .Max();
        return max + 1;
    }

    /// <summary>Henüz kaydedilmemiş (aynı işlemde eklenen) belgeler için sırayı kaydırır.</summary>
    private static int PendingCount(string prefix, Func<IEnumerable<string>> pendingNumbers)
        => pendingNumbers().Count(n => n is not null && n.StartsWith(prefix));
}
