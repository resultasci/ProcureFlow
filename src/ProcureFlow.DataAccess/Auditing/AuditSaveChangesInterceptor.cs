using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using ProcureFlow.Entities.Auditing;
using ProcureFlow.Entities.Common;

namespace ProcureFlow.DataAccess.Auditing;

/// <summary>
/// EF Core kaydetme ara katmanı: her SaveChanges öncesinde eklenen, değişen ve (yumuşak) silinen
/// kayıtları yakalar; kayıt başarılı olunca kim/ne zaman/ne değişti bilgisini AuditLogs tablosuna yazar.
/// İş kodunun hiçbir yerinde ayrıca log çağrısı gerekmez.
/// </summary>
public sealed class AuditSaveChangesInterceptor : SaveChangesInterceptor
{
    /// <summary>İzlenmeyen teknik alanlar.</summary>
    private static readonly HashSet<string> IgnoredProperties = new() { "CreatedAt", "UpdatedAt", "IsDeleted", "RowVersion", "Content" };

    /// <summary>Değeri yazılmayan, yalnızca "değişti" olarak işaretlenen hassas alanlar.</summary>
    private static readonly HashSet<string> MaskedProperties = new() { "PasswordHash" };

    /// <summary>Kaydın okunur adını vermek için sırayla bakılan alanlar.</summary>
    private static readonly string[] LabelProperties = { "RequestNo", "DocumentNo", "CompanyName", "FullName", "Code", "Name", "Title", "LevelName" };

    /// <summary>Alt kayıtların (kalem, imza) bağlı olduğu belgeyi bulmak için yabancı anahtarlar.</summary>
    private static readonly (string ForeignKey, string ParentType)[] ParentKeys =
    {
        ("PurchaseRequestId", "PurchaseRequest"), ("QuotationId", "Quotation"),
        ("PurchaseOrderId", "PurchaseOrder"), ("InvoiceId", "Invoice")
    };

    private readonly IAuditContext _context;
    private readonly List<PendingAudit> _pending = new();
    private bool _writing;

    public AuditSaveChangesInterceptor(IAuditContext context) => _context = context;

    private sealed record PendingAudit(EntityEntry<BaseEntity> Entry, AuditAction Action, string? Changes);

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Capture(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Capture(eventData.Context);
        return ValueTask.FromResult(result);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        if (Flush(eventData.Context)) eventData.Context!.SaveChanges();
        _writing = false;
        return result;
    }

    public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        if (Flush(eventData.Context)) await eventData.Context!.SaveChangesAsync(cancellationToken);
        _writing = false;
        return result;
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        _pending.Clear();
        _writing = false;
    }

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        SaveChangesFailed(eventData);
        return Task.CompletedTask;
    }

    private void Capture(DbContext? db)
    {
        if (db is null || _writing || AuditScope.IsSuppressed) return;
        _pending.Clear();

        foreach (var entry in db.ChangeTracker.Entries<BaseEntity>())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    _pending.Add(new PendingAudit(entry, AuditAction.Eklendi, null));
                    break;
                case EntityState.Modified when entry.Entity.IsDeleted && !(bool)entry.Property(nameof(BaseEntity.IsDeleted)).OriginalValue!:
                    _pending.Add(new PendingAudit(entry, AuditAction.Silindi, null));
                    break;
                case EntityState.Modified:
                    if (Describe(entry) is { Length: > 0 } changes)
                        _pending.Add(new PendingAudit(entry, AuditAction.Guncellendi, changes));
                    break;
            }
        }
    }

    /// <summary>Bekleyen izleri (artık kimlikleri belli) bağlama ekler; yazılacak bir şey varsa true döner.</summary>
    private bool Flush(DbContext? db)
    {
        if (db is null || _writing || _pending.Count == 0) return false;

        var now = _context.Now;
        var logs = _pending.Select(p => ToLog(p, now)).ToList();
        _pending.Clear();

        _writing = true; // ikinci SaveChanges kendi eklediğimiz logları yeniden yakalamasın
        db.Set<AuditLog>().AddRange(logs);
        return true;
    }

    private AuditLog ToLog(PendingAudit p, DateTime now)
    {
        var entry = p.Entry;
        var type = entry.Metadata.ClrType.Name;
        var log = new AuditLog
        {
            Timestamp = now,
            UserId = _context.UserId,
            UserName = _context.UserName,
            Action = p.Action,
            EntityType = type,
            EntityId = entry.Entity.Id,
            EntityLabel = Label(entry),
            Changes = p.Changes
        };

        if (type.EndsWith("Item") || type == "RequestApproval")
        {
            foreach (var (fk, parentType) in ParentKeys)
            {
                if (entry.Metadata.FindProperty(fk) is null) continue;
                log.ParentType = parentType;
                log.ParentId = entry.Property(fk).CurrentValue as int?;
                break;
            }
        }
        return log;
    }

    private static string? Describe(EntityEntry entry)
    {
        var lines = new List<string>();
        foreach (var property in entry.Properties)
        {
            var name = property.Metadata.Name;
            if (!property.IsModified || IgnoredProperties.Contains(name)) continue;
            if (Equals(property.OriginalValue, property.CurrentValue)) continue;

            lines.Add(MaskedProperties.Contains(name)
                ? $"{name}: değiştirildi"
                : $"{name}: {Format(property.OriginalValue)} → {Format(property.CurrentValue)}");
        }
        return lines.Count == 0 ? null : string.Join("\n", lines);
    }

    private static string? Label(EntityEntry entry)
    {
        var values = LabelProperties
            .Select(p => entry.Metadata.ClrType.GetProperty(p)?.GetValue(entry.Entity) as string)
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .ToList();

        // Ürün gibi hem kodu hem adı olan kayıtlarda ikisi birlikte okunur.
        var code = entry.Metadata.ClrType.GetProperty("Code")?.GetValue(entry.Entity) as string;
        var name = entry.Metadata.ClrType.GetProperty("Name")?.GetValue(entry.Entity) as string;
        if (!string.IsNullOrWhiteSpace(code) && !string.IsNullOrWhiteSpace(name)) return Truncate($"{code} · {name}");

        return values.Count == 0 ? null : Truncate(values[0]!);
    }

    private static string Truncate(string text) => text.Length <= 200 ? text : text[..200];

    private static string Format(object? value) => value switch
    {
        null => "—",
        bool b => b ? "Evet" : "Hayır",
        decimal d => d.ToString("N2", CultureInfo.GetCultureInfo("tr-TR")),
        DateTime dt => dt.TimeOfDay == TimeSpan.Zero ? dt.ToString("dd.MM.yyyy") : dt.ToString("dd.MM.yyyy HH:mm"),
        string s when s.Length == 0 => "—",
        string s => s.Length > 120 ? s[..120] + "…" : s,
        _ => value.ToString() ?? "—"
    };
}
