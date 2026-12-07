using Microsoft.EntityFrameworkCore;
using ProcureFlow.Business.Common;
using ProcureFlow.DataAccess.Context;
using ProcureFlow.Entities.Enums;

namespace ProcureFlow.Business.Services;

public sealed record BackupFile(string Path, string Name, DateTime CreatedAt, long SizeBytes)
{
    public string SizeText => $"{SizeBytes / 1024m / 1024m:0.0} MB";
}

/// <summary>
/// SQL Server veritabanının tam yedeğini (.bak) alır. Yedek, SQL Server hizmetinin kendisi tarafından yazılır;
/// LocalDB kullanıcının hesabıyla çalıştığı için varsayılan klasör (Belgeler\ProcureFlow\Yedekler) yazılabilirdir.
/// Geri yükleme bilinçli olarak arayüze konmamıştır (tüm verinin üzerine yazar); README'de adımları anlatılmıştır.
/// </summary>
public class BackupService
{
    private readonly ProcureFlowDbContext _db;
    private readonly UserSession _session;
    private readonly IDateTimeProvider _clock;

    public BackupService(ProcureFlowDbContext db, UserSession session, IDateTimeProvider clock)
    {
        _db = db;
        _session = session;
        _clock = clock;
    }

    public static string DefaultFolder =>
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ProcureFlow", "Yedekler");

    public async Task<BackupFile> BackupAsync(string? folder = null)
    {
        _session.RequireRole(UserRole.Yonetici);
        if (!_db.Database.IsSqlServer())
            throw new BusinessRuleException("Yedekleme yalnızca SQL Server veritabanında yapılabilir.");

        folder ??= DefaultFolder;
        Directory.CreateDirectory(folder);
        var database = _db.Database.GetDbConnection().Database;
        var path = System.IO.Path.Combine(folder, $"{database}_{_clock.Now:yyyyMMdd_HHmmss}.bak");

        // Veritabanı adı tanımlayıcı olduğu için parametre olamaz; köşeli parantez kaçışıyla güvenli hale getirilir.
        var quoted = "[" + database.Replace("]", "]]") + "]";
#pragma warning disable EF1002 // yalnızca veritabanı adı birleştirilir; bağlantı dizesinden gelir ve köşeli parantezle kaçışlıdır. Yol ve ad parametredir.
        await _db.Database.ExecuteSqlRawAsync(
            $"BACKUP DATABASE {quoted} TO DISK = {{0}} WITH INIT, COPY_ONLY, NAME = {{1}}",
            path, $"ProcureFlow yedeği {_clock.Now:dd.MM.yyyy HH:mm}");
#pragma warning restore EF1002

        var info = new FileInfo(path);
        return new BackupFile(path, info.Name, info.CreationTime, info.Exists ? info.Length : 0);
    }

    public List<BackupFile> List(string? folder = null)
    {
        _session.RequireRole(UserRole.Yonetici);
        folder ??= DefaultFolder;
        if (!Directory.Exists(folder)) return [];
        return new DirectoryInfo(folder).GetFiles("*.bak")
            .OrderByDescending(f => f.CreationTime)
            .Select(f => new BackupFile(f.FullName, f.Name, f.CreationTime, f.Length))
            .ToList();
    }
}
