using ProcureFlow.Entities.Catalog;
using ProcureFlow.Entities.Organization;
using ProcureFlow.Entities.Suppliers;

namespace ProcureFlow.Business.Validation;

public sealed class DepartmentValidator : ValidatorBase<Department>
{
    protected override void DefineRules(Department d)
    {
        Required(d.Code, "Departman kodu");
        MaxLength(d.Code, 10, "Departman kodu");
        Required(d.Name, "Departman adı");
        MaxLength(d.Name, 100, "Departman adı");
        NotNegative(d.AnnualBudget, "Yıllık bütçe");
    }
}

public sealed class EmployeeValidator : ValidatorBase<Employee>
{
    protected override void DefineRules(Employee e)
    {
        Required(e.FirstName, "Ad");
        MaxLength(e.FirstName, 50, "Ad");
        Required(e.LastName, "Soyad");
        MaxLength(e.LastName, 50, "Soyad");
        Required(e.Username, "Kullanıcı adı");
        MaxLength(e.Username, 50, "Kullanıcı adı");
        ValidEmail(e.Email, "E-posta", required: true);
        ValidPhone(e.Phone, "Telefon");
        MustSelect(e.DepartmentId, "Departman");
    }
}

public sealed class CategoryValidator : ValidatorBase<Category>
{
    protected override void DefineRules(Category c)
    {
        Required(c.Name, "Kategori adı");
        MaxLength(c.Name, 100, "Kategori adı");
        MaxLength(c.Description, 500, "Açıklama");
    }
}

public sealed class ProductValidator : ValidatorBase<Product>
{
    protected override void DefineRules(Product p)
    {
        Required(p.Code, "Ürün kodu");
        MaxLength(p.Code, 30, "Ürün kodu");
        Required(p.Name, "Ürün adı");
        MaxLength(p.Name, 150, "Ürün adı");
        MustSelect(p.CategoryId, "Kategori");
        NotNegative(p.EstimatedUnitPrice, "Tahmini birim fiyat");
        NotNegative(p.StockQuantity, "Stok miktarı");
        NotNegative(p.MinimumStockLevel, "Minimum stok seviyesi");
    }
}

public sealed class SupplierValidator : ValidatorBase<Supplier>
{
    protected override void DefineRules(Supplier s)
    {
        Required(s.CompanyName, "Firma adı");
        MaxLength(s.CompanyName, 200, "Firma adı");

        // Vergi numarası 10 hane (tüzel kişi) veya 11 hane (T.C. kimlik no, şahıs firması) olmalıdır.
        Required(s.TaxNumber, "Vergi numarası");
        if (!string.IsNullOrWhiteSpace(s.TaxNumber) &&
            (!s.TaxNumber.All(char.IsDigit) || s.TaxNumber.Length is not (10 or 11)))
            Error("Vergi numarası 10 veya 11 haneli rakamlardan oluşmalıdır.");

        ValidEmail(s.Email, "E-posta");
        ValidPhone(s.Phone, "Telefon");
        MaxLength(s.Address, 500, "Adres");
    }
}
