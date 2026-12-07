namespace ProcureFlow.Entities.Common;

/// <summary>Oluşturulma ve güncellenme zamanı otomatik tutulan varlıklar.</summary>
public interface IAuditable
{
    DateTime CreatedAt { get; set; }
    DateTime? UpdatedAt { get; set; }
}
