namespace ProcureFlow.Business.Common;

public class EntityNotFoundException : BusinessRuleException
{
    public EntityNotFoundException(string entityName, int id)
        : base($"{entityName} bulunamadı (Id: {id}).") { }
}
