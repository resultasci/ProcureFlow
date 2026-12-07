using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Columns;
using DevExpress.XtraGrid.Views.Tile;
using ProcureFlow.Entities.Suppliers;
using ProcureFlow.WinUI.Infrastructure;

namespace ProcureFlow.WinUI.Modules;

/// <summary>
/// Tedarikçileri kart olarak gösteren görünüm: baş harf avatarı, firma adı, şehir ve yetkili,
/// kategoriler ve yıldızlı puan. Liste görünümüyle aynı veri kaynağını kullanır.
/// </summary>
internal static class SupplierCardView
{
    private static readonly Color[] AvatarColors =
    {
        Color.FromArgb(30, 120, 215), Color.FromArgb(36, 145, 72), Color.FromArgb(130, 60, 200),
        Color.FromArgb(230, 126, 0), Color.FromArgb(0, 150, 136), Color.FromArgb(210, 50, 50)
    };

    public static TileView Create(GridControl grid)
    {
        var view = new TileView(grid);
        grid.ViewCollection.Add(view);

        view.OptionsTiles.ItemSize = new Size(360, 164);
        view.OptionsTiles.IndentBetweenItems = 14;
        view.OptionsTiles.Padding = new Padding(4, 8, 4, 8);
        view.OptionsTiles.Orientation = Orientation.Vertical;
        view.OptionsTiles.RowCount = 0;
        view.OptionsTiles.HighlightFocusedTileStyle = HighlightFocusedTileStyle.Border;
        view.OptionsFind.AlwaysVisible = true;
        view.OptionsFind.FindNullPrompt = "Aramak için yazın...";

        var initials = Unbound(view, "Initials");
        var name = Field(view, nameof(Supplier.CompanyName));
        var location = Unbound(view, "Location");
        var categories = Unbound(view, "CategoryList");
        var rating = Unbound(view, "Stars");
        var status = Unbound(view, "StatusText");

        view.CustomUnboundColumnData += (_, e) =>
        {
            if (!e.IsGetData || e.Row is not Supplier s) return;
            e.Value = e.Column.FieldName switch
            {
                "Initials" => Initials(s.CompanyName),
                "Location" => string.Join("  ·  ", new[] { s.City, s.ContactName }.Where(x => !string.IsNullOrWhiteSpace(x))),
                "CategoryList" => s.Categories.Count == 0 ? "Kategori atanmamış" : string.Join(", ", s.Categories.Select(c => c.Name).OrderBy(n => n)),
                "Stars" => Stars(s.Rating),
                "StatusText" => s.IsActive ? string.Empty : "Pasif",
                _ => null
            };
        };

        // Avatarın rengi firma adına göre sabit seçilir; her açılışta aynı firma aynı rengi alır.
        view.ItemCustomize += (_, e) =>
        {
            if (view.GetRow(e.RowHandle) is not Supplier s) return;
            var color = AvatarColors[Math.Abs(StableHash(s.CompanyName)) % AvatarColors.Length];
            e.Item.Elements[0].Appearance.Normal.BackColor = color;
        };

        var avatar = Element(view, initials, 14, 14);
        avatar.Width = 52;
        avatar.Height = 52;
        avatar.Appearance.Normal.Font = new Font("Segoe UI Semibold", 15f);
        avatar.Appearance.Normal.ForeColor = Color.White;
        avatar.Appearance.Normal.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Center;
        avatar.Appearance.Normal.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Center;

        var title = Element(view, name, 80, 14);
        title.Width = 264;
        title.Height = 26;
        title.Appearance.Normal.Font = new Font("Segoe UI Semibold", 11f);
        title.Appearance.Normal.TextOptions.WordWrap = DevExpress.Utils.WordWrap.NoWrap;
        title.Appearance.Normal.TextOptions.Trimming = DevExpress.Utils.Trimming.EllipsisCharacter;

        var place = Element(view, location, 80, 44);
        place.Width = 264;
        place.Appearance.Normal.TextOptions.WordWrap = DevExpress.Utils.WordWrap.NoWrap;
        place.Appearance.Normal.BindForeColor(() => StatusColors.Muted);

        var cats = Element(view, categories, 16, 82);
        cats.Width = 328;
        cats.Appearance.Normal.TextOptions.WordWrap = DevExpress.Utils.WordWrap.NoWrap;
        cats.Appearance.Normal.TextOptions.Trimming = DevExpress.Utils.Trimming.EllipsisCharacter;

        var stars = Element(view, rating, 16, 116);
        stars.Appearance.Normal.Font = new Font("Segoe UI", 11f);
        stars.Appearance.Normal.BindForeColor(() => StatusColors.Orange);

        var passive = Element(view, status, 290, 118);
        passive.Appearance.Normal.BindForeColor(() => StatusColors.Red);
        passive.Appearance.Normal.Font = new Font("Segoe UI Semibold", 9f);

        return view;
    }

    private static GridColumn Field(TileView view, string field)
    {
        var col = view.Columns.AddField(field);
        col.Visible = true;
        return col;
    }

    private static GridColumn Unbound(TileView view, string field)
    {
        var col = Field(view, field);
        col.UnboundDataType = typeof(string);
        return col;
    }

    private static TileViewItemElement Element(TileView view, GridColumn column, int x, int y)
    {
        var element = new TileViewItemElement
        {
            Column = column,
            TextAlignment = TileItemContentAlignment.Manual,
            TextLocation = new Point(x, y)
        };
        view.TileTemplate.Add(element);
        return element;
    }

    internal static string Initials(string company)
    {
        var words = company.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var letters = words.Take(2).Select(w => char.ToUpper(w[0], new System.Globalization.CultureInfo("tr-TR")));
        return string.Concat(letters);
    }

    internal static string Stars(decimal rating)
    {
        var full = (int)Math.Round(rating, MidpointRounding.AwayFromZero);
        full = Math.Clamp(full, 0, 5);
        return new string('★', full) + new string('☆', 5 - full) + $"  {rating:0.0}";
    }

    // string.GetHashCode her çalıştırmada değişir; renk sabit kalsın diye basit bir özet kullanılır.
    private static int StableHash(string text)
    {
        unchecked
        {
            var hash = 17;
            foreach (var ch in text) hash = hash * 31 + ch;
            return hash;
        }
    }
}
