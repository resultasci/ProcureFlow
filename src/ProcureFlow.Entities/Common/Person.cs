namespace ProcureFlow.Entities.Common;

/// <summary>Kişi bilgisi taşıyan varlıkların soyut atası.</summary>
public abstract class Person : BaseEntity
{
    private string _email = string.Empty;

    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string? Phone { get; set; }

    /// <summary>E-posta her zaman küçük harfe çevrilip boşlukları temizlenerek saklanır (kapsülleme).</summary>
    public string Email
    {
        get => _email;
        set => _email = (value ?? string.Empty).Trim().ToLowerInvariant();
    }

    public string FullName => $"{FirstName} {LastName}".Trim();

    public override string ToString() => FullName;
}
