using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using ProcureFlow.DataAccess.Context;
using ProcureFlow.Entities.Common;

namespace ProcureFlow.DataAccess.Repositories;

/// <summary>EF Core tabanlı generic repository. Özel sorgu gerektiren varlıklar bu sınıftan türetilebilir.</summary>
public class Repository<T> : IRepository<T> where T : BaseEntity
{
    protected readonly ProcureFlowDbContext Context;
    protected readonly DbSet<T> Set;

    public Repository(ProcureFlowDbContext context)
    {
        Context = context ?? throw new ArgumentNullException(nameof(context));
        Set = context.Set<T>();
    }

    public virtual async Task<T?> GetByIdAsync(int id, params Expression<Func<T, object>>[] includes)
    {
        IQueryable<T> query = Set;
        foreach (var include in includes)
            query = query.Include(include);

        return await query.FirstOrDefaultAsync(x => x.Id == id);
    }

    public virtual async Task<List<T>> GetAllAsync(
        Expression<Func<T, bool>>? filter = null,
        params Expression<Func<T, object>>[] includes)
    {
        IQueryable<T> query = Set;
        foreach (var include in includes)
            query = query.Include(include);

        if (filter is not null)
            query = query.Where(filter);

        return await query.ToListAsync();
    }

    public Task<bool> AnyAsync(Expression<Func<T, bool>> predicate) => Set.AnyAsync(predicate);

    public IQueryable<T> Table => Set;

    public IQueryable<T> Query() => Set.AsNoTracking();

    public async Task AddAsync(T entity) => await Set.AddAsync(entity);

    public void Update(T entity) => Set.Update(entity);

    public void Remove(T entity) => Set.Remove(entity);

    public void ExpectVersion(T entity, byte[]? version)
    {
        var entry = Context.Entry(entity);
        if (version is not null) entry.Property(x => x.RowVersion).OriginalValue = version;
        if (entry.State == EntityState.Unchanged) entry.State = EntityState.Modified;
    }

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        => Context.SaveChangesAsync(cancellationToken);
}
