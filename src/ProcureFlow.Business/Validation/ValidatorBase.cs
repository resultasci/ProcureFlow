using System.Text.RegularExpressions;

namespace ProcureFlow.Business.Validation;

/// <summary>
/// Doğrulayıcıların soyut atası. Alt sınıflar yalnızca <see cref="DefineRules"/> metodunu yazar;
/// sık kullanılan kontroller burada yardımcı metot olarak hazırdır.
/// </summary>
public abstract partial class ValidatorBase<T> : IValidator<T>
{
    private ValidationResult _result = new();

    public ValidationResult Validate(T entity)
    {
        _result = new ValidationResult();
        if (entity is null)
        {
            _result.AddError("Kayıt boş olamaz.");
            return _result;
        }

        DefineRules(entity);
        return _result;
    }

    protected abstract void DefineRules(T entity);

    protected void Error(string message) => _result.AddError(message);

    protected void Required(string? value, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(value))
            Error($"{fieldName} boş bırakılamaz.");
    }

    protected void MaxLength(string? value, int max, string fieldName)
    {
        if (value is not null && value.Length > max)
            Error($"{fieldName} en fazla {max} karakter olabilir.");
    }

    protected void Positive(decimal value, string fieldName)
    {
        if (value <= 0)
            Error($"{fieldName} sıfırdan büyük olmalıdır.");
    }

    protected void NotNegative(decimal value, string fieldName)
    {
        if (value < 0)
            Error($"{fieldName} negatif olamaz.");
    }

    protected void InRange(decimal value, decimal min, decimal max, string fieldName)
    {
        if (value < min || value > max)
            Error($"{fieldName} {min} ile {max} arasında olmalıdır.");
    }

    protected void ValidEmail(string? value, string fieldName, bool required = false)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            if (required) Error($"{fieldName} boş bırakılamaz.");
            return;
        }

        if (!EmailRegex().IsMatch(value.Trim()))
            Error($"{fieldName} geçerli bir e-posta adresi değil.");
    }

    protected void ValidPhone(string? value, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        var digits = new string(value.Where(char.IsDigit).ToArray());
        if (digits.Length is < 10 or > 13)
            Error($"{fieldName} geçerli bir telefon numarası değil.");
    }

    protected void MustSelect(int id, string fieldName)
    {
        if (id <= 0)
            Error($"{fieldName} seçilmelidir.");
    }

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex EmailRegex();
}
