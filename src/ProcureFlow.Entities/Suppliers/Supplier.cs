using ProcureFlow.Entities.Catalog;
using ProcureFlow.Entities.Common;

namespace ProcureFlow.Entities.Suppliers;

public class Supplier : BaseEntity
{
    public const decimal MinRating = 0m;
    public const decimal MaxRating = 5m;

    private decimal _rating;

    public string CompanyName { get; set; } = string.Empty;
    public string TaxNumber { get; set; } = string.Empty;
    public string? ContactName { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? City { get; set; }
    public string? Address { get; set; }
    public bool IsActive { get; set; } = true;

    /// <summary>Tedarikçi puanı; 0 ile 5 arasında tutulur (kapsülleme ile doğrulama).</summary>
    public decimal Rating
    {
        get => _rating;
        set
        {
            if (value < MinRating || value > MaxRating)
                throw new ArgumentOutOfRangeException(nameof(Rating), $"Puan {MinRating}-{MaxRating} arasında olmalıdır.");
            _rating = value;
        }
    }

    public ICollection<Category> Categories { get; set; } = new List<Category>();

    public override string ToString() => CompanyName;
}
