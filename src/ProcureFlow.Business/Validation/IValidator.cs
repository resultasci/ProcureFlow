using ProcureFlow.Business.Common;

namespace ProcureFlow.Business.Validation;

public interface IValidator<in T>
{
    ValidationResult Validate(T entity);
}

public static class ValidatorExtensions
{
    /// <summary>Doğrulama başarısızsa tüm hatalarla birlikte <see cref="ValidationException"/> fırlatır.</summary>
    public static void ValidateAndThrow<T>(this IValidator<T> validator, T entity)
    {
        var result = validator.Validate(entity);
        if (!result.IsValid)
            throw new ValidationException(result.Errors);
    }
}
