namespace ProcureFlow.Entities.Common;

/// <summary>Veritabanından fiziksel olarak silinmeyip "silindi" olarak işaretlenen varlıklar.</summary>
public interface ISoftDeletable
{
    bool IsDeleted { get; set; }
}
