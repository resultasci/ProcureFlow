using System.Linq.Expressions;
using ProcureFlow.Entities.Common;

namespace ProcureFlow.DataAccess.Repositories;

/// <summary>Tüm varlıklar için ortak veri erişim sözleşmesi (generic repository).</summary>
public interface IRepository<T> where T : BaseEntity
{
    Task<T?> GetByIdAsync(int id, params Expression<Func<T, object>>[] includes);

    Task<List<T>> GetAllAsync(
        Expression<Func<T, bool>>? filter = null,
        params Expression<Func<T, object>>[] includes);

    Task<bool> AnyAsync(Expression<Func<T, bool>> predicate);

    /// <summary>Takip edilen (değişiklikleri kaydedilebilen) sorgu; Include/ThenInclude ile ilişkili verileri yüklemek için.</summary>
    IQueryable<T> Table { get; }

    /// <summary>Özel sorgular (sayfalama, gruplama vb.) için takip edilmeyen IQueryable döner.</summary>
    IQueryable<T> Query();

    Task AddAsync(T entity);
    void Update(T entity);
    void Remove(T entity);

    /// <summary>
    /// Takip edilen kaydın, kullanıcının düzenlemeye başladığı sürümle kaydedilmesini sağlar: arada başka biri
    /// kaydı değiştirdiyse kaydetme <c>ConcurrencyConflictException</c> ile reddedilir. Alt kayıtlar değişse bile
    /// ana kaydın sürümü artar.
    /// </summary>
    void ExpectVersion(T entity, byte[]? version);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
