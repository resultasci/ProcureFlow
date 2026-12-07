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
        ClientSize = new Size(600, 560);
        IconOptions.SvgImage = Icons.Get(Icons.Order);

        var current = TryParse(currentConnectionString);
        var y = 16;
        var title = new LabelControl { Text = "Veritabanı bağlantısı kurulamadı", Location = new Point(20, y) };
        title.Appearance.Font = new Font("Segoe UI Semibold", 13f);
        y += 34;

        var why = new LabelControl
        {
            AutoSizeMode = LabelAutoSizeMode.None, Location = new Point(20, y), Size = new Size(560, 74), AllowHtmlString = true,
            Text = Explain(error, current?.DataSource) +
                   $"<br><color={Hex(StatusColors.Muted)}>Ayrıntı: {System.Net.WebUtility.HtmlEncode(Shorten(error?.Message))}</color>"
        };
        why.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
        y += 82;

        _mode.Location = new Point(20, y);
        _mode.Size = new Size(560, 52);
        _mode.Properties.Items.Add(new DevExpress.XtraEditors.Controls.RadioGroupItem(0, "Bu bilgisayardaki LocalDB (tek kullanıcı, kurulum gerektirmez — önerilen)"));
        _mode.Properties.Items.Add(new DevExpress.XtraEditors.Controls.RadioGroupItem(1, "SQL Server sunucusu (birden fazla kişi aynı veriyi kullanacaksa)"));
        _mode.Properties.Columns = 1;
        _mode.SelectedIndex = current is null || current.DataSource.StartsWith("(localdb)", StringComparison.OrdinalIgnoreCase) ? 0 : 1;
        y += 62;

        LabelControl Caption(string text, int top) => new() { Text = text, Location = new Point(20, top + 4) };
        _server.Location = new Point(170, y); _server.Width = 410;
        _server.Properties.NullValuePrompt = @"ör. SUNUCU\SQLEXPRESS veya 192.168.1.10";
        _server.Text = current?.DataSource ?? LocalDbServer;
        var serverCaption = Caption("Sunucu", y);
        y += 34;
        _database.Location = new Point(170, y); _database.Width = 410;
        _database.Text = string.IsNullOrWhiteSpace(current?.InitialCatalog) ? "ProcureFlowDb" : current.InitialCatalog;
        var dbCaption = Caption("Veritabanı adı", y);
        y += 34;
        _windowsAuth.Location = new Point(168, y); _windowsAuth.Width = 300;
        _windowsAuth.Checked = current?.IntegratedSecurity ?? true;
        y += 30;
        _user.Location = new Point(170, y); _user.Width = 200;
        _user.Text = current?.UserID ?? "";
        var userCaption = Caption("Kullanıcı adı", y);
        y += 34;
        _password.Location = new Point(170, y); _password.Width = 200;
        _password.Properties.UseSystemPasswordChar = true;
        var passCaption = Caption("Parola", y);
        y += 40;
        _demo.Location = new Point(18, y); _demo.Width = 400;
        y += 34;

        _result.AutoSizeMode = LabelAutoSizeMode.None;
        _result.Location = new Point(20, y);
        _result.Size = new Size(560, 40);
        _result.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;

        var download = new HyperlinkLabelControl { Text = "LocalDB yüklü değil mi? İndirme ve kurulum sayfası", Location = new Point(20, ClientSize.Height - 82), Cursor = Cursors.Hand };
        download.HyperlinkClick += (_, _) => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(LocalDbDownloadUrl) { UseShellExecute = true });

        var test = new SimpleButton { Text = "Bağlantıyı Test Et", Size = new Size(160, 34), Location = new Point(20, ClientSize.Height - 50) };
        test.ImageOptions.SvgImage = Icons.Get(Icons.Refresh);
        test.ImageOptions.SvgImageSize = new Size(16, 16);
        test.Click += async (_, _) => await TestAsync();
        var save = new SimpleButton { Text = "Kaydet ve Başlat", Size = new Size(160, 34), Location = new Point(ClientSize.Width - 290, ClientSize.Height - 50) };
        save.Appearance.FontStyleDelta = FontStyle.Bold;
        save.ImageOptions.SvgImage = Icons.Get(Icons.Approve);
        save.ImageOptions.SvgImageSize = new Size(16, 16);
        save.Click += async (_, _) => await SaveAsync();
        var exit = new SimpleButton { Text = "Çıkış", Size = new Size(110, 34), Location = new Point(ClientSize.Width - 122, ClientSize.Height - 50), DialogResult = DialogResult.Cancel };
        CancelButton = exit;

        Controls.AddRange([title, why, _mode, serverCaption, _server, dbCaption, _database, _windowsAuth, userCaption, _user,
            passCaption, _password, _demo, _result, download, test, save, exit]);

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
