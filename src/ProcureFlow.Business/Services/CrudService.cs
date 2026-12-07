using ProcureFlow.Business.Common;
using ProcureFlow.Business.Services.Interfaces;
using ProcureFlow.Business.Validation;
using ProcureFlow.DataAccess.Repositories;
using ProcureFlow.Entities.Common;

namespace ProcureFlow.Business.Services;

/// <summary>
/// Generic CRUD servisi. Ekleme/güncelleme öncesi doğrulama yapar; alt sınıflar
/// Before* kancalarını ezerek (override) varlığa özgü iş kurallarını ekler.
/// </summary>
public class CrudService<T> : ICrudService<T> where T : BaseEntity
{
    protected readonly IRepository<T> Repository;
    private readonly IValidator<T>? _validator;

    public CrudService(IRepository<T> repository, IValidator<T>? validator = null)
    {
        Repository = repository;
        _validator = validator;
    }

    protected virtual string EntityDisplayName => typeof(T).Name;

    public virtual Task<List<T>> GetAllAsync() => Repository.GetAllAsync();

    public virtual async Task<T> GetByIdAsync(int id)
        => await Repository.GetByIdAsync(id) ?? throw new EntityNotFoundException(EntityDisplayName, id);

    /// <summary>Oturumdaki kullanıcı bu kayıtları ekleyip değiştirebilir mi? Arayüz düğmeleri buna göre gösterilir.</summary>
    public virtual bool CanModify => true;

    /// <summary>Ekle/güncelle/sil öncesi yetki kontrolü; yetkisizse BusinessRuleException fırlatır.</summary>
    protected virtual void EnsureCanModify(T entity) { }

    public async Task<T> AddAsync(T entity)
    {
        EnsureCanModify(entity);
        _validator?.ValidateAndThrow(entity);
        await BeforeAddAsync(entity);
        await Repository.AddAsync(entity);
        await Repository.SaveChangesAsync();
        return entity;
    }

    public async Task<T> UpdateAsync(T entity)
    {
        EnsureCanModify(entity);
        _validator?.ValidateAndThrow(entity);
        await BeforeUpdateAsync(entity);
        Repository.Update(entity);
        await Repository.SaveChangesAsync();
        return entity;
    }

    public async Task DeleteAsync(int id)
    {
        var entity = await GetByIdAsync(id);
        EnsureCanModify(entity);
        await BeforeDeleteAsync(entity);
        Repository.Remove(entity);
        await Repository.SaveChangesAsync();
    }

    protected virtual Task BeforeAddAsync(T entity) => Task.CompletedTask;
    protected virtual Task BeforeUpdateAsync(T entity) => Task.CompletedTask;
    protected virtual Task BeforeDeleteAsync(T entity) => Task.CompletedTask;
}
