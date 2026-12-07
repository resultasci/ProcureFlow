using ProcureFlow.Entities.Common;

namespace ProcureFlow.Business.Services.Interfaces;

/// <summary>Ana veri (master data) ekranları için ortak servis sözleşmesi.</summary>
public interface ICrudService<T> where T : BaseEntity
{
    Task<List<T>> GetAllAsync();
    Task<T> GetByIdAsync(int id);
    Task<T> AddAsync(T entity);
    Task<T> UpdateAsync(T entity);
    Task DeleteAsync(int id);

    /// <summary>Oturumdaki kullanıcı ekleme/düzenleme/silme yapabilir mi?</summary>
    bool CanModify { get; }
}
