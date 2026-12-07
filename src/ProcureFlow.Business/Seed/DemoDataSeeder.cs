using Microsoft.EntityFrameworkCore;
using ProcureFlow.Business.Approvals;
using ProcureFlow.Business.Common;
using ProcureFlow.Business.Security;
using ProcureFlow.DataAccess.Context;
using ProcureFlow.DataAccess.Auditing;
using ProcureFlow.Entities.Catalog;
using ProcureFlow.Entities.Documents;
using ProcureFlow.Entities.Enums;
using ProcureFlow.Entities.Organization;
using ProcureFlow.Entities.Requests;
using ProcureFlow.Entities.Suppliers;

namespace ProcureFlow.Business.Seed;

/// <summary>
/// Boş bir veritabanını, ekranların ve grafiklerin anlamlı görünmesi için son 6 aya yayılmış
/// gerçekçi demo verileriyle doldurur. Tüm firma ve kişi adları kurgusaldır.
/// </summary>
public sealed class DemoDataSeeder
{
    /// <summary>Demo kullanıcıları (README'de de listelenir). Yalnızca yerel demo veritabanı içindir.</summary>
    public static readonly (string Username, string Password, UserRole Role)[] DemoUsers =
    {
        ("admin", "Admin123!", UserRole.Yonetici),
        ("satinalma", "Satin123!", UserRole.SatinAlmaUzmani),
        ("bt.mudur", "Mudur123!", UserRole.DepartmanYoneticisi),
        ("personel", "Personel123!", UserRole.Personel)
    };

    private readonly ProcureFlowDbContext _db;
    private readonly IPasswordHasher _hasher;
    private readonly IDateTimeProvider _clock;
    private readonly ApprovalChain _chain;
    private Employee _generalManager = null!;
    private readonly Random _random = new(2026);
    private readonly Dictionary<string, int> _sequences = new();

    public DemoDataSeeder(ProcureFlowDbContext db, IPasswordHasher hasher, IDateTimeProvider clock, ApprovalChain chain)
    {
        _db = db;
        _hasher = hasher;
        _clock = clock;
        _chain = chain;
    }

    public async Task<bool> SeedIfEmptyAsync()
    {
        if (await _db.Departments.IgnoreQueryFilters().AnyAsync())
            return false;

        // Demo verisi "kullanıcı işlemi" değildir; hareket geçmişine yazılmaz.
        using var _ = AuditScope.Suppress();
        var departments = CreateDepartments();
        var employees = CreateEmployees(departments);
        var categories = CreateCategories();
        var products = CreateProducts(categories);
        var suppliers = CreateSuppliers(categories);

        _db.AddRange(departments);
        _db.AddRange(employees);
        _db.AddRange(categories);
        _db.AddRange(products);
        _db.AddRange(suppliers);
        await _db.SaveChangesAsync();

        CreateHistory(departments, employees, products, suppliers);
        await _db.SaveChangesAsync();
        return true;
    }

    // ---------------------------------------------------------------- ana veriler

    private static List<Department> CreateDepartments() => new()
    {
        new() { Code = "GM", Name = "Genel Müdürlük", AnnualBudget = 600_000m },
        new() { Code = "BT", Name = "Bilgi Teknolojileri", AnnualBudget = 1_200_000m },
        new() { Code = "URT", Name = "Üretim", AnnualBudget = 2_500_000m },
        new() { Code = "IK", Name = "İnsan Kaynakları", AnnualBudget = 300_000m },
        new() { Code = "MUH", Name = "Muhasebe ve Finans", AnnualBudget = 250_000m },
        new() { Code = "SAT", Name = "Satın Alma", AnnualBudget = 200_000m }
    };

    private List<Employee> CreateEmployees(List<Department> d)
    {
        Department Dept(string code) => d.Single(x => x.Code == code);

        Employee Make(string first, string last, string username, string password, UserRole role, string dept) => new()
        {
            FirstName = first,
            LastName = last,
            Username = username,
            Email = $"{username}@procureflow.demo",
            Phone = $"0532 {_random.Next(100, 999)} {_random.Next(10, 99)} {_random.Next(10, 99)}",
            PasswordHash = _hasher.Hash(password),
            Role = role,
            Department = Dept(dept)
        };

        return new List<Employee>
        {
            Make("Selin", "Aydın", "admin", "Admin123!", UserRole.Yonetici, "GM"),
            Make("Burak", "Demirtaş", "satinalma", "Satin123!", UserRole.SatinAlmaUzmani, "SAT"),
            Make("Elif", "Korkmaz", "bt.mudur", "Mudur123!", UserRole.DepartmanYoneticisi, "BT"),
            Make("Murat", "Yıldırım", "uretim.mudur", "Mudur123!", UserRole.DepartmanYoneticisi, "URT"),
            Make("Zeynep", "Arslan", "ik.mudur", "Mudur123!", UserRole.DepartmanYoneticisi, "IK"),
            Make("Can", "Öztürk", "personel", "Personel123!", UserRole.Personel, "BT"),
            Make("Ayşe", "Çelik", "ayse.celik", "Personel123!", UserRole.Personel, "URT"),
            Make("Emre", "Şahin", "emre.sahin", "Personel123!", UserRole.Personel, "MUH")
        };
    }

    private static List<Category> CreateCategories() => new()
    {
        new() { Name = "Bilgisayar ve Donanım", Description = "Dizüstü/masaüstü bilgisayar, monitör, çevre birimleri" },
        new() { Name = "Yazılım ve Lisans", Description = "Yazılım lisansları ve abonelikler" },
        new() { Name = "Kırtasiye", Description = "Ofis kırtasiye malzemeleri" },
        new() { Name = "Temizlik ve Hijyen", Description = "Temizlik ve hijyen ürünleri" },
        new() { Name = "Ofis Mobilyası", Description = "Masa, sandalye, dolap" },
        new() { Name = "Üretim Sarf Malzemesi", Description = "Üretim hattı sarf ve bakım malzemeleri" }
    };

    private static List<Product> CreateProducts(List<Category> c)
    {
        Category Cat(string name) => c.Single(x => x.Name.StartsWith(name));

        Product P(string code, string name, string cat, UnitType unit, decimal price, decimal stock, decimal min) => new()
        {
            Code = code, Name = name, Category = Cat(cat), Unit = unit,
            EstimatedUnitPrice = price, StockQuantity = stock, MinimumStockLevel = min
        };

        return new List<Product>
        {
            P("BLG-001", "Dizüstü Bilgisayar 15.6\" i7 / 16 GB", "Bilgisayar", UnitType.Adet, 42_000m, 4, 3),
            P("BLG-002", "Monitör 27\" QHD", "Bilgisayar", UnitType.Adet, 9_500m, 6, 4),
            P("BLG-003", "Kablosuz Klavye-Mouse Seti", "Bilgisayar", UnitType.Adet, 1_250m, 5, 10),
            P("BLG-004", "Ağ Anahtarı 24 Port Gigabit", "Bilgisayar", UnitType.Adet, 14_800m, 1, 1),
            P("BLG-005", "Lazer Yazıcı Toneri", "Bilgisayar", UnitType.Adet, 2_100m, 3, 8),
            P("YZL-001", "Ofis Yazılımı Yıllık Lisans", "Yazılım", UnitType.Adet, 4_200m, 0, 0),
            P("YZL-002", "Antivirüs Kurumsal Lisans (1 Kullanıcı)", "Yazılım", UnitType.Adet, 650m, 0, 0),
            P("KRT-001", "A4 Fotokopi Kağıdı (5'li Koli)", "Kırtasiye", UnitType.Kutu, 780m, 12, 20),
            P("KRT-002", "Tükenmez Kalem (50'li)", "Kırtasiye", UnitType.Paket, 320m, 9, 5),
            P("KRT-003", "Klasör Geniş", "Kırtasiye", UnitType.Adet, 45m, 140, 50),
            P("TMZ-001", "Yüzey Temizleyici 5 L", "Temizlik", UnitType.Adet, 210m, 18, 15),
            P("TMZ-002", "Kağıt Havlu (12'li)", "Temizlik", UnitType.Paket, 365m, 7, 20),
            P("TMZ-003", "El Dezenfektanı 1 L", "Temizlik", UnitType.Adet, 140m, 30, 25),
            P("MOB-001", "Ergonomik Ofis Koltuğu", "Ofis Mobilyası", UnitType.Adet, 8_900m, 2, 2),
            P("MOB-002", "Çalışma Masası 160x80", "Ofis Mobilyası", UnitType.Adet, 6_400m, 3, 1),
            P("URS-001", "Endüstriyel Rulman 6205", "Üretim", UnitType.Adet, 185m, 120, 200),
            P("URS-002", "Hidrolik Yağ 20 L", "Üretim", UnitType.Adet, 2_450m, 14, 10),
            P("URS-003", "İş Eldiveni (12'li)", "Üretim", UnitType.Paket, 290m, 25, 40),
            P("URS-004", "Kesici Disk 115 mm (25'li)", "Üretim", UnitType.Paket, 540m, 30, 20)
        };
    }

    private static List<Supplier> CreateSuppliers(List<Category> c)
    {
        Category Cat(string name) => c.Single(x => x.Name.StartsWith(name));

        Supplier S(string name, string tax, string contact, string city, decimal rating, params string[] cats)
        {
            var supplier = new Supplier
            {
                CompanyName = name, TaxNumber = tax, ContactName = contact, City = city, Rating = rating,
                Email = $"satis@{tax}.demo", Phone = $"0212 {tax[..3]} {tax[3..5]} {tax[5..7]}",
                Address = $"{city} Organize Sanayi Bölgesi, No: {tax[^2..]}"
            };
            foreach (var cat in cats) supplier.Categories.Add(Cat(cat));
            return supplier;
        }

        return new List<Supplier>
        {
            S("Deniz Bilişim Teknolojileri A.Ş.", "4810235671", "Hakan Deniz", "İstanbul", 4.6m, "Bilgisayar", "Yazılım"),
            S("Atlas Donanım ve Sistem Ltd. Şti.", "1953872460", "Gökhan Atlas", "Ankara", 4.1m, "Bilgisayar"),
            S("Mavi Yazılım Çözümleri Ltd. Şti.", "7302914586", "Derya Mavi", "İzmir", 4.3m, "Yazılım"),
            S("Nova Teknoloji Market Ltd. Şti.", "9264017385", "Cem Nova", "Elazığ", 3.9m, "Bilgisayar"),
            S("Kartal Ofis ve Kırtasiye Ltd. Şti.", "2648109375", "Sevgi Kartal", "Elazığ", 3.8m, "Kırtasiye", "Temizlik"),
            S("Parlak Temizlik Ürünleri San. Tic.", "5571920834", "Oğuz Parlak", "Malatya", 4.4m, "Temizlik"),
            S("Ergon Ofis Mobilyaları A.Ş.", "6039417258", "Leyla Ergon", "Kayseri", 4.7m, "Ofis Mobilyası"),
            S("Doğan Endüstriyel Malzeme Ltd. Şti.", "8126354097", "Kemal Doğan", "Bursa", 4.2m, "Üretim"),
            S("Yıldız Hırdavat ve Sanayi Ltd. Şti.", "3487261590", "Tuba Yıldız", "Elazığ", 3.6m, "Üretim", "Temizlik")
        };
    }

    // ---------------------------------------------------------------- süreç geçmişi

    private void CreateHistory(List<Department> departments, List<Employee> employees, List<Product> products, List<Supplier> suppliers)
    {
        var today = _clock.Today;
        var admin = employees.Single(e => e.Role == UserRole.Yonetici);
        _generalManager = admin;

        Employee ManagerOf(Department d) =>
            employees.FirstOrDefault(e => e.DepartmentId == d.Id && e.Role == UserRole.DepartmanYoneticisi) ?? admin;

        Employee RequesterOf(Department d) =>
            employees.Where(e => e.DepartmentId == d.Id && e.Role != UserRole.DepartmanYoneticisi).OrderBy(_ => _random.Next()).FirstOrDefault()
            ?? employees.FirstOrDefault(e => e.DepartmentId == d.Id) ?? admin; // yönetici kendi talebini onaylayamaz

        var scenarios = new (string Title, string Dept, (string Code, decimal Qty)[] Items)[]
        {
            ("Yeni işe başlayan yazılımcılar için bilgisayar", "BT", new[] { ("BLG-001", 3m), ("BLG-002", 3m), ("BLG-003", 3m) }),
            ("Ofis yazılımı lisans yenilemesi", "BT", new[] { ("YZL-001", 25m), ("YZL-002", 40m) }),
            ("Aylık kırtasiye ihtiyacı", "MUH", new[] { ("KRT-001", 15m), ("KRT-002", 4m), ("KRT-003", 60m) }),
            ("Üretim hattı rulman yenileme", "URT", new[] { ("URS-001", 300m), ("URS-002", 6m) }),
            ("Temizlik malzemesi alımı", "IK", new[] { ("TMZ-001", 20m), ("TMZ-002", 30m), ("TMZ-003", 40m) }),
            ("Toplantı salonu mobilya yenileme", "GM", new[] { ("MOB-001", 8m), ("MOB-002", 2m) }),
            ("İş güvenliği eldiven ve disk alımı", "URT", new[] { ("URS-003", 60m), ("URS-004", 40m) }),
            ("Sunucu odası ağ anahtarı", "BT", new[] { ("BLG-004", 2m) }),
            ("Yazıcı toner stoku", "MUH", new[] { ("BLG-005", 12m) }),
            ("Depo bakım yağı alımı", "URT", new[] { ("URS-002", 8m), ("URS-003", 30m) })
        };

        // Son 6 ay: her ay birkaç talep, tüm süreçten geçip faturalanmış.
        var index = 0;
        for (var monthsAgo = 6; monthsAgo >= 1; monthsAgo--)
        {
            var monthStart = new DateTime(today.Year, today.Month, 1).AddMonths(-monthsAgo);
            var requestsThisMonth = 2 + _random.Next(0, 2);

            for (var n = 0; n < requestsThisMonth; n++)
            {
                var scenario = scenarios[index++ % scenarios.Length];
                var dept = departments.Single(d => d.Code == scenario.Dept);
                var date = monthStart.AddDays(_random.Next(0, 18));
                BuildCompletedFlow(scenario.Title, dept, RequesterOf(dept), ManagerOf(dept), scenario.Items, products, suppliers, date, today);
            }
        }

        // Bu ayın açık işleri: farklı aşamalarda bekleyen talepler.
        var thisMonth = new DateTime(today.Year, today.Month, 1);
        var bt = departments.Single(d => d.Code == "BT");
        var urt = departments.Single(d => d.Code == "URT");
        var ik = departments.Single(d => d.Code == "IK");
        var muh = departments.Single(d => d.Code == "MUH");

        AddRequest("Stajyerler için monitör ve klavye", bt, RequesterOf(bt), new[] { ("BLG-002", 2m), ("BLG-003", 4m) },
            products, Max(thisMonth, today.AddDays(-2)), RequestStatus.OnayBekliyor);
        AddRequest("Kesici disk ve eldiven ihtiyacı", urt, RequesterOf(urt), new[] { ("URS-004", 25m), ("URS-003", 20m) },
            products, Max(thisMonth, today.AddDays(-1)), RequestStatus.OnayBekliyor);
        AddRequest("Eğitim salonu kırtasiye", ik, RequesterOf(ik), new[] { ("KRT-002", 3m), ("KRT-003", 40m) },
            products, today, RequestStatus.Taslak);

        // Departman limitini (50.000 ₺) aşan talep: BT müdürü imzaladı, genel müdür onayı bekleniyor.
        var bigRequest = AddRequest("Yeni proje ekibi için dizüstü bilgisayar ve ağ anahtarı", bt, RequesterOf(bt),
            new[] { ("BLG-001", 2m), ("BLG-004", 1m) }, products, Max(thisMonth, today.AddDays(-3)), RequestStatus.OnayBekliyor);
        var firstLevel = _chain.Head;
        bigRequest.Approvals.Add(new RequestApproval
        {
            Level = firstLevel.Level, LevelName = firstLevel.Name, Approver = ManagerOf(bt),
            ApprovedAt = bigRequest.RequestDate.AddDays(1).AddHours(9)
        });

        AddRequest("Kağıt havlu ve dezenfektan", muh, RequesterOf(muh), new[] { ("TMZ-002", 25m), ("TMZ-003", 20m) },
            products, Max(thisMonth, today.AddDays(-5)), RequestStatus.Onaylandi, admin);

        // Teklif aşamasında: üç tedarikçiden teklif gelmiş, karar bekleniyor (AI karşılaştırma demosu için).
        var quoting = AddRequest("Yeni ekip için dizüstü bilgisayar", bt, RequesterOf(bt), new[] { ("BLG-001", 4m), ("BLG-003", 4m) },
            products, Max(thisMonth, today.AddDays(-6)), RequestStatus.TeklifAsamasinda, ManagerOf(bt));
        foreach (var supplier in SuppliersFor(quoting, suppliers).Take(3))
            AddQuotation(quoting, supplier, quoting.RequestDate.AddDays(_random.Next(1, 4)), QuotationStatus.Beklemede);

        // Sipariş verilmiş, teslimat bekleniyor.
        BuildOpenOrderFlow("Hidrolik yağ acil alım", urt, RequesterOf(urt), ManagerOf(urt), new[] { ("URS-002", 10m) },
            products, suppliers, Max(thisMonth, today.AddDays(-4)));

    }

    private static DateTime Max(DateTime a, DateTime b) => a > b ? a : b;

    private void BuildCompletedFlow(string title, Department dept, Employee requester, Employee approver,
        (string Code, decimal Qty)[] items, List<Product> products, List<Supplier> suppliers, DateTime date, DateTime today)
    {
        var request = AddRequest(title, dept, requester, items, products, date, RequestStatus.Tamamlandi, approver);

        var quotations = SuppliersFor(request, suppliers).Take(2 + _random.Next(0, 2))
            .Select(s => AddQuotation(request, s, date.AddDays(_random.Next(1, 4)), QuotationStatus.Reddedildi))
            .ToList();

        var winner = quotations.OrderBy(q => q.GrandTotal).First();
        winner.Status = QuotationStatus.KabulEdildi;

        var orderDate = winner.DocumentDate.AddDays(1);

        // Ara sıra: önce düşük puanlı tedarikçiye verilen sipariş iptal edilip kazanan teklife geçilmiş.
        var shaky = quotations.FirstOrDefault(q => q != winner && q.Supplier.Rating < 4.0m);
        if (shaky is not null && _random.NextDouble() < 0.5)
        {
            var cancelled = CreateOrderFromQuotation(shaky, winner.DocumentDate);
            cancelled.Status = OrderStatus.IptalEdildi;
            cancelled.Notes = "Tedarikçi teslim tarihini karşılayamadı; sipariş iptal edilip diğer teklife geçildi.";
        }

        var order = CreateOrderFromQuotation(winner, orderDate);
        order.Status = OrderStatus.TeslimAlindi;
        // Teslim zamanı tedarikçinin güvenilirliğine göre: düşük puanlılar daha sık gecikir.
        var lateChance = (double)(5m - winner.Supplier.Rating) / 3.0;
        order.DeliveredAt = order.ExpectedDeliveryDate!.Value
            .AddDays(_random.NextDouble() < lateChance ? _random.Next(1, 7) : -_random.Next(0, 3))
            .AddHours(9 + _random.Next(0, 8));
        if (order.DeliveredAt > today) order.DeliveredAt = today.AddHours(-2);
        foreach (var item in order.Items) item.ReceivedQuantity = item.Quantity;

        var invoiceDate = orderDate.AddDays(winner.DeliveryDays);
        if (invoiceDate > today) invoiceDate = today;

        var invoice = new Invoice
        {
            DocumentNo = NextNo("FTR", invoiceDate),
            DocumentDate = invoiceDate,
            DueDate = invoiceDate.AddDays(30),
            Supplier = winner.Supplier,
            PurchaseOrder = order
        };
        foreach (var item in order.Items)
            invoice.Items.Add(new InvoiceItem { Product = item.Product, Quantity = item.Quantity, UnitPrice = item.UnitPrice, VatRate = item.VatRate });

        // Vadesi geçen faturaların çoğu ödenmiş; bir kısmı gecikmiş veya kısmen ödenmiş kalır.
        var roll = _random.NextDouble();
        if (invoice.DueDate < today && roll < 0.75)
        {
            invoice.PaidAmount = invoice.GrandTotal;
            invoice.Status = InvoiceStatus.Odendi;
        }
        else if (roll < 0.9)
        {
            invoice.PaidAmount = Math.Round(invoice.GrandTotal * 0.4m, 2);
            invoice.Status = InvoiceStatus.KismenOdendi;
        }

        _db.Invoices.Add(invoice);
    }

    private void BuildOpenOrderFlow(string title, Department dept, Employee requester, Employee approver,
        (string Code, decimal Qty)[] items, List<Product> products, List<Supplier> suppliers, DateTime date)
    {
        var request = AddRequest(title, dept, requester, items, products, date, RequestStatus.SiparisVerildi, approver);
        var quotation = AddQuotation(request, SuppliersFor(request, suppliers).First(), date, QuotationStatus.KabulEdildi);
        var order = CreateOrderFromQuotation(quotation, date.AddDays(1));
        order.Status = OrderStatus.TedarikciyeGonderildi;
    }

    private PurchaseRequest AddRequest(string title, Department dept, Employee requester, (string Code, decimal Qty)[] items,
        List<Product> products, DateTime date, RequestStatus status, Employee? approver = null)
    {
        var request = new PurchaseRequest
        {
            RequestNo = NextNo("TLP", date),
            Title = title,
            Description = $"{dept.Name} departmanı ihtiyacı.",
            RequestDate = date,
            NeededByDate = date.AddDays(14 + _random.Next(0, 14)),
            Department = dept,
            Requester = requester,
            Status = status
        };

        if (approver is not null && status is not (RequestStatus.Taslak or RequestStatus.OnayBekliyor))
        {
            request.ApprovedBy = approver;
            request.ApprovedAt = date.AddDays(1).AddHours(10);
        }

        foreach (var (code, qty) in items)
            request.Items.Add(new PurchaseRequestItem { Product = products.Single(p => p.Code == code), Quantity = qty });

        // Onaylanmış taleplerde tutarın gerektirdiği her seviye için imza kaydı (1: departman yöneticisi, 2: genel müdür).
        if (request.ApprovedAt is { } approvedAt)
        {
            foreach (var level in _chain.RequiredLevels(request.EstimatedTotal))
                request.Approvals.Add(new RequestApproval
                {
                    Level = level.Level,
                    LevelName = level.Name,
                    Approver = level.Level == 1 ? approver! : _generalManager,
                    ApprovedAt = approvedAt.AddHours(level.Level - 1)
                });
            request.ApprovedBy = request.Approvals.Last().Approver;
        }

        _db.PurchaseRequests.Add(request);
        return request;
    }

    private Quotation AddQuotation(PurchaseRequest request, Supplier supplier, DateTime date, QuotationStatus status)
    {
        var quotation = new Quotation
        {
            DocumentNo = NextNo("TKL", date),
            DocumentDate = date,
            ValidUntil = date.AddDays(20),
            DeliveryDays = 2 + _random.Next(0, 12),
            Supplier = supplier,
            PurchaseRequest = request,
            Status = status
        };

        foreach (var item in request.Items)
        {
            // Tahmini fiyatın %85-%115'i arasında gerçekçi teklif fiyatı.
            var factor = 0.85m + (decimal)_random.NextDouble() * 0.30m;
            quotation.Items.Add(new QuotationItem
            {
                Product = item.Product,
                Quantity = item.Quantity,
                UnitPrice = Math.Round(item.Product.EstimatedUnitPrice * factor, 2),
                VatRate = item.Product.Category.Name.StartsWith("Kırtasiye") ? 10m : 20m,
                SupplierDiscountRate = _random.Next(0, 3) * 2.5m
            });
        }

        _db.Quotations.Add(quotation);
        return quotation;
    }

    private PurchaseOrder CreateOrderFromQuotation(Quotation quotation, DateTime date)
    {
        var order = new PurchaseOrder
        {
            DocumentNo = NextNo("SIP", date),
            DocumentDate = date,
            ExpectedDeliveryDate = date.AddDays(quotation.DeliveryDays),
            Supplier = quotation.Supplier,
            PurchaseRequest = quotation.PurchaseRequest,
            Quotation = quotation,
            Notes = $"{quotation.DocumentNo} numaralı tekliften oluşturuldu."
        };

        foreach (var item in quotation.Items)
        {
            order.Items.Add(new PurchaseOrderItem
            {
                Product = item.Product,
                Quantity = item.Quantity,
                UnitPrice = Math.Round(item.UnitPrice * (1 - item.DiscountRate / 100m), 2),
                VatRate = item.VatRate
            });
        }

        _db.PurchaseOrders.Add(order);
        return order;
    }

    private IEnumerable<Supplier> SuppliersFor(PurchaseRequest request, List<Supplier> suppliers)
    {
        var categoryNames = request.Items.Select(i => i.Product.Category.Name).ToHashSet();
        return suppliers
            .Where(s => s.Categories.Any(c => categoryNames.Contains(c.Name)))
            .OrderBy(_ => _random.Next());
    }

    private string NextNo(string prefix, DateTime date)
    {
        var key = $"{prefix}-{date.Year}-";
        _sequences[key] = _sequences.GetValueOrDefault(key) + 1;
        return $"{key}{_sequences[key]:0000}";
    }
}
