using Microsoft.EntityFrameworkCore;
using ProcureFlow.Business.Common;
using ProcureFlow.DataAccess.Context;
using ProcureFlow.Entities.Documents;
using ProcureFlow.Entities.Enums;

namespace ProcureFlow.Business.Services;

/// <summary>Listede gösterilen ek bilgisi (içerik yüklenmez).</summary>
public sealed record AttachmentInfo(int Id, string FileName, long SizeBytes, string? Note, string UploadedBy, DateTime UploadedAt, bool CanDelete)
{
    public string SizeText => SizeBytes switch
    {
        < 1024 => $"{SizeBytes} B",
        < 1024 * 1024 => $"{SizeBytes / 1024m:0.#} KB",
        _ => $"{SizeBytes / 1024m / 1024m:0.#} MB"
    };
}

/// <summary>Belgelere dosya ekleme: teklif PDF'i, fatura taraması, irsaliye, sözleşme vb.</summary>
public class AttachmentService
{
    /// <summary>Çalıştırılabilir dosyalar güvenlik nedeniyle kabul edilmez.</summary>
    private static readonly HashSet<string> BlockedExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".exe", ".bat", ".cmd", ".com", ".msi", ".ps1", ".vbs", ".js", ".scr", ".dll", ".lnk", ".reg" };

    private readonly ProcureFlowDbContext _db;
    private readonly UserSession _session;

    public AttachmentService(ProcureFlowDbContext db, UserSession session)
    {
        _db = db;
        _session = session;
    }

    public async Task<List<AttachmentInfo>> GetAsync(string entityType, int entityId)
    {
        var user = _session.RequireUser();
        var isAdmin = user.Role == UserRole.Yonetici;
        var rows = await _db.Attachments.AsNoTracking()
            .Where(a => a.EntityType == entityType && a.EntityId == entityId)
            .OrderByDescending(a => a.CreatedAt)
            .Select(a => new { a.Id, a.FileName, a.SizeBytes, a.Note, a.UploadedById, a.UploadedBy.FirstName, a.UploadedBy.LastName, a.CreatedAt })
            .ToListAsync();
        return rows.Select(a => new AttachmentInfo(a.Id, a.FileName, a.SizeBytes, a.Note, $"{a.FirstName} {a.LastName}",
            a.CreatedAt, isAdmin || a.UploadedById == user.Id)).ToList();
    }

    public Task<int> CountAsync(string entityType, int entityId)
        => _db.Attachments.CountAsync(a => a.EntityType == entityType && a.EntityId == entityId);

    public async Task<AttachmentInfo> AddAsync(string entityType, int entityId, string fileName, byte[] content, string? note = null)
    {
        var user = _session.RequireUser();
        fileName = Path.GetFileName(fileName);
        if (string.IsNullOrWhiteSpace(fileName)) throw new BusinessRuleException("Dosya adı boş olamaz.");
        if (BlockedExtensions.Contains(Path.GetExtension(fileName)))
            throw new BusinessRuleException("Güvenlik nedeniyle çalıştırılabilir dosyalar (exe, bat, js vb.) eklenemez.");
        if (content.Length == 0) throw new BusinessRuleException("Dosya boş.");
        if (content.Length > DocumentAttachment.MaxSizeBytes)
            throw new BusinessRuleException($"Dosya en fazla {DocumentAttachment.MaxSizeBytes / 1024 / 1024} MB olabilir.");

        var attachment = new DocumentAttachment
        {
            EntityType = entityType, EntityId = entityId, FileName = fileName, Content = content,
            SizeBytes = content.Length, Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(), UploadedById = user.Id
        };
        _db.Attachments.Add(attachment);
        await _db.SaveChangesAsync();
        return new AttachmentInfo(attachment.Id, fileName, content.Length, attachment.Note, user.FullName, attachment.CreatedAt, true);
    }

    public async Task<(string FileName, byte[] Content)> GetContentAsync(int id)
    {
        _session.RequireUser();
        var a = await _db.Attachments.AsNoTracking().Where(x => x.Id == id).Select(x => new { x.FileName, x.Content }).FirstOrDefaultAsync()
                ?? throw new EntityNotFoundException("Ek", id);
        return (a.FileName, a.Content);
    }

    /// <summary>Eki yalnızca ekleyen kişi veya yönetici kaldırabilir (yumuşak silme; denetim kaydına düşer).</summary>
    public async Task DeleteAsync(int id)
    {
        var user = _session.RequireUser();
        var a = await _db.Attachments.FirstOrDefaultAsync(x => x.Id == id) ?? throw new EntityNotFoundException("Ek", id);
        if (a.UploadedById != user.Id && user.Role != UserRole.Yonetici)
            throw new BusinessRuleException("Eki yalnızca ekleyen kişi veya yönetici kaldırabilir.");
        _db.Attachments.Remove(a);
        await _db.SaveChangesAsync();
    }
}
