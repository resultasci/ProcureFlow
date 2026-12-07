using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using DevExpress.XtraEditors;
using Microsoft.Data.SqlClient;
using ProcureFlow.WinUI.Infrastructure;

namespace ProcureFlow.WinUI.Forms;

/// <summary>
/// İlk kurulum / bağlantı sorunu ekranı. Veritabanına ulaşılamadığında açılır: kullanıcı LocalDB ya da bir
/// SQL Server sunucusu seçer, bağlantıyı test eder ve kaydeder. Ayar, kullanıcının yerel uygulama klasöründeki
/// appsettings.json dosyasına yazılır (program klasörü yazılamaz olsa bile çalışır). Veritabanı ve tablolar,
/// uygulama ilk açıldığında otomatik oluşturulur.
/// </summary>
public sealed class DatabaseSetupForm : XtraForm
{
    public const string LocalDbServer = @"(localdb)\MSSQLLocalDB";
    private const string LocalDbDownloadUrl = "https://learn.microsoft.com/sql/database-engine/configure-windows/sql-server-express-localdb";

    public static string UserSettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ProcureFlow", "appsettings.json");

    private readonly RadioGroup _mode = new();
    private readonly TextEdit _server = new();
    private readonly TextEdit _database = new();
    private readonly CheckEdit _windowsAuth = new() { Text = "Windows hesabımla bağlan", Checked = true };
    private readonly TextEdit _user = new();
    private readonly TextEdit _password = new();
    private readonly CheckEdit _demo = new() { Text = "Örnek (demo) verilerle başlat", Checked = true };
    private readonly LabelControl _result = new();

    public DatabaseSetupForm(string? currentConnectionString, Exception? error)
    {
        Text = "ProcureFlow · Veritabanı Kurulumu";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = MaximizeBox = false;
        ClientSize = new Size(640, 800);
        IconOptions.SvgImage = Icons.Get(Icons.Order);

        var current = TryParse(currentConnectionString);

        var title = new LabelControl { Text = "Veritabanı bağlantısı kurulamadı", AutoSizeMode = LabelAutoSizeMode.Vertical };
        title.Appearance.Font = new Font("Segoe UI Semibold", 13f);
        var why = new LabelControl
        {
            AutoSizeMode = LabelAutoSizeMode.Vertical, AllowHtmlString = true,
            Text = Explain(error, current?.DataSource) +
                   $"<br><br><color={Hex(StatusColors.Muted)}>Ayrıntı: {System.Net.WebUtility.HtmlEncode(Shorten(error?.Message))}</color>"
        };
        why.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;

        _mode.Properties.Items.Add(new DevExpress.XtraEditors.Controls.RadioGroupItem(0, "Bu bilgisayardaki LocalDB — tek kullanıcı, önerilen"));
        _mode.Properties.Items.Add(new DevExpress.XtraEditors.Controls.RadioGroupItem(1, "SQL Server sunucusu — birden fazla kişi aynı veriyi kullanacaksa"));
        _mode.Properties.Columns = 1;
        _mode.SelectedIndex = current is null || current.DataSource.StartsWith("(localdb)", StringComparison.OrdinalIgnoreCase) ? 0 : 1;

        _server.Properties.NullValuePrompt = @"ör. SUNUCU\SQLEXPRESS veya 192.168.1.10";
        _server.Text = current?.DataSource ?? LocalDbServer;
        _database.Text = string.IsNullOrWhiteSpace(current?.InitialCatalog) ? "ProcureFlowDb" : current.InitialCatalog;
        _windowsAuth.Checked = current?.IntegratedSecurity ?? true;
        _user.Text = current?.UserID ?? "";
        _password.Properties.UseSystemPasswordChar = true;
        _result.AutoSizeMode = LabelAutoSizeMode.Vertical;
        _result.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;

        var download = new HyperlinkLabelControl { Text = "LocalDB yüklü değil mi? İndirme ve kurulum sayfası", Cursor = Cursors.Hand };
        download.HyperlinkClick += (_, _) => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(LocalDbDownloadUrl) { UseShellExecute = true });

        // Yerleşim LayoutControl ile: yazı tipi ve ekran ölçeği ne olursa olsun alanlar çakışmaz.
        var layout = new DevExpress.XtraLayout.LayoutControl { Dock = DockStyle.Fill };
        layout.BeginUpdate();
        void Plain(Control c) => layout.Root.AddItem(string.Empty, c).TextVisible = false;
        Plain(title);
        Plain(why);
        var connection = layout.Root.AddGroup("Bağlantı");
        connection.AddItem(string.Empty, _mode).TextVisible = false;
        connection.AddItem("Sunucu", _server);
        connection.AddItem("Veritabanı adı", _database);
        connection.AddItem(string.Empty, _windowsAuth).TextVisible = false;
        connection.AddItem("Kullanıcı adı", _user);
        connection.AddItem("Parola", _password);
        Plain(_demo);
        Plain(_result);
        Plain(download);
        layout.Root.AddItem(new DevExpress.XtraLayout.EmptySpaceItem());
        layout.EndUpdate();

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 54, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(10, 8, 10, 8) };
        SimpleButton Button(string text, string icon, int width)
        {
            var b = new SimpleButton { Text = text, Size = new Size(width, 34), Margin = new Padding(6, 0, 0, 0) };
            if (icon.Length > 0) { b.ImageOptions.SvgImage = Icons.Get(icon); b.ImageOptions.SvgImageSize = new Size(16, 16); }
            buttons.Controls.Add(b);
            return b;
        }
        var exit = Button("Çıkış", "", 100);
        exit.DialogResult = DialogResult.Cancel;
        var save = Button("Kaydet ve Başlat", Icons.Approve, 190);
        save.Appearance.FontStyleDelta = FontStyle.Bold;
        save.Click += async (_, _) => await SaveAsync();
        var test = Button("Bağlantıyı Test Et", Icons.Refresh, 190);
        test.Click += async (_, _) => await TestAsync();
        CancelButton = exit;

        Controls.Add(layout);
        Controls.Add(buttons);

        _mode.SelectedIndexChanged += (_, _) =>
        {
            if (_mode.SelectedIndex == 0) { _server.Text = LocalDbServer; _windowsAuth.Checked = true; }
            else if (_server.Text == LocalDbServer) _server.Text = @".\SQLEXPRESS";
            UpdateState();
        };
        _windowsAuth.CheckedChanged += (_, _) => UpdateState();
        UpdateState();
    }

    private void UpdateState()
    {
        var localDb = _mode.SelectedIndex == 0;
        _server.Enabled = !localDb;
        _windowsAuth.Enabled = !localDb;
        _user.Enabled = _password.Enabled = !localDb && !_windowsAuth.Checked;
    }

    /// <summary>Girilen bilgilerden bağlantı dizesi. Veritabanı yoksa uygulama ilk açılışta oluşturur.</summary>
    public string BuildConnectionString(string? database = null)
    {
        var builder = new SqlConnectionStringBuilder
        {
            DataSource = _mode.SelectedIndex == 0 ? LocalDbServer : _server.Text.Trim(),
            InitialCatalog = database ?? _database.Text.Trim(),
            TrustServerCertificate = true,
            MultipleActiveResultSets = false,
            ConnectTimeout = 8
        };
        if (_mode.SelectedIndex == 0 || _windowsAuth.Checked) builder.IntegratedSecurity = true;
        else
        {
            builder.UserID = _user.Text.Trim();
            builder.Password = _password.Text;
        }
        return builder.ConnectionString;
    }

    private async Task<bool> TestAsync()
    {
        if (string.IsNullOrWhiteSpace(_server.Text) || string.IsNullOrWhiteSpace(_database.Text))
        {
            ShowResult("Sunucu ve veritabanı adı boş olamaz.", ok: false);
            return false;
        }
        UseWaitCursor = true;
        ShowResult("Bağlanılıyor…", ok: true);
        try
        {
            // Veritabanı henüz oluşmamış olabilir; sunucuya master üzerinden bağlanılır.
            await using var connection = new SqlConnection(BuildConnectionString("master"));
            await connection.OpenAsync();
            ShowResult($"Bağlantı başarılı (SQL Server {connection.ServerVersion}). \"{_database.Text.Trim()}\" veritabanı yoksa ilk açılışta oluşturulacak.", ok: true);
            return true;
        }
        catch (Exception ex)
        {
            ShowResult("Bağlanılamadı: " + Shorten(ex.Message), ok: false);
            return false;
        }
        finally
        {
            UseWaitCursor = false;
        }
    }

    private async Task SaveAsync()
    {
        if (!await TestAsync()) return;

        // Mevcut kullanıcı ayarları (ör. yapay zeka anahtarı) korunur; yalnızca bağlantı ve demo ayarı yazılır.
        JsonObject root;
        try { root = File.Exists(UserSettingsPath) ? JsonNode.Parse(await File.ReadAllTextAsync(UserSettingsPath)) as JsonObject ?? [] : []; }
        catch (JsonException) { root = []; }
        root["ConnectionStrings"] = new JsonObject { ["ProcureFlow"] = BuildConnectionString() };
        var app = root["App"] as JsonObject ?? [];
        app["SeedDemoData"] = _demo.Checked;
        root["App"] = app;

        Directory.CreateDirectory(Path.GetDirectoryName(UserSettingsPath)!);
        await File.WriteAllTextAsync(UserSettingsPath, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        DialogResult = DialogResult.OK;
        Close();
    }

    private void ShowResult(string text, bool ok)
    {
        _result.Text = text;
        _result.Appearance.ForeColor = ok ? StatusColors.Green : StatusColors.Red;
    }

    private static string Explain(Exception? error, string? server)
    {
        var message = error?.ToString() ?? "";
        if (server?.StartsWith("(localdb)", StringComparison.OrdinalIgnoreCase) == true &&
            (message.Contains("LocalDB", StringComparison.OrdinalIgnoreCase) || message.Contains("network-related", StringComparison.OrdinalIgnoreCase) || message.Contains("ağ ile ilgili", StringComparison.OrdinalIgnoreCase)))
            return "Bu bilgisayarda <b>SQL Server LocalDB</b> bulunamadı ya da başlatılamadı. LocalDB'yi kurabilir (aşağıdaki bağlantı, ücretsiz) " +
                   "veya ağdaki bir SQL Server sunucusunu seçebilirsiniz.";
        if (message.Contains("Login failed", StringComparison.OrdinalIgnoreCase) || message.Contains("oturum açma", StringComparison.OrdinalIgnoreCase))
            return "Sunucuya ulaşıldı ama <b>oturum açılamadı</b>. Kullanıcı adı/parolayı ya da Windows hesabınızın yetkisini kontrol edin.";
        return "Uygulama veritabanına ulaşamadı. Sunucu adını kontrol edin, bağlantıyı test edin ve kaydedin; " +
               "veritabanı ve tablolar ilk açılışta otomatik oluşturulur.";
    }

    private static SqlConnectionStringBuilder? TryParse(string? connectionString)
    {
        try { return string.IsNullOrWhiteSpace(connectionString) ? null : new SqlConnectionStringBuilder(connectionString); }
        catch (ArgumentException) { return null; }
    }

    private static string Shorten(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "-";
        var firstLine = text.Split('\n')[0].Trim();
        return firstLine.Length > 220 ? firstLine[..220] + "…" : firstLine;
    }

    private static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
}
