namespace ProcureFlow.Business.Common;

/// <summary>Kullanıcı girdisi doğrulamadan geçemediğinde fırlatılır; tüm hataları birlikte taşır.</summary>
public class ValidationException : BusinessRuleException
{
    public IReadOnlyList<string> Errors { get; }

    public ValidationException(IEnumerable<string> errors)
        : this(errors.ToList()) { }

    private ValidationException(List<string> errors)
        : base("Lütfen aşağıdaki hataları düzeltin:" + Environment.NewLine + string.Join(Environment.NewLine, errors.Select(e => "• " + e)))
    {
        Errors = errors;
    }
}
