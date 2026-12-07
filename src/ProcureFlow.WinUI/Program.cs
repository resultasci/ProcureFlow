using System.Globalization;
using DevExpress.LookAndFeel;
using DevExpress.XtraEditors;
using DevExpress.XtraSplashScreen;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProcureFlow.Business.DependencyInjection;
using ProcureFlow.Business.Seed;
using ProcureFlow.WinUI.Forms;
using ProcureFlow.WinUI.Infrastructure;

namespace ProcureFlow.WinUI;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        ConfigureCulture();
        WindowsFormsSettings.SetPerMonitorDpiAware();
        TurkishLocalization.Apply();
        UiSettings.Current.ApplyTheme();

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
        {
            ErrorLog.Write(e.Exception);
            Messages.ShowError(null, e.Exception);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is not Exception ex) return;
            ErrorLog.Write(ex);
            Messages.ShowError(null, ex);
        };

        // Veritabanına ulaşılamazsa (ilk kurulum, LocalDB yok, sunucu adı yanlış) kurulum ekranı açılır;
        // kullanıcı bağlantıyı test edip kaydeder, uygulama yeni ayarlarla yeniden dener.
        var configuration = BuildConfiguration();
        var services = BuildServices(configuration);
        while (!InitializeDatabase(services, configuration, out var error))
        {
            services.Dispose();
            using (var setup = new DatabaseSetupForm(configuration.GetConnectionString("ProcureFlow"), error))
            {
                if (setup.ShowDialog() != DialogResult.OK) return;
            }
            configuration = BuildConfiguration();
            services = BuildServices(configuration);
        }
        using var _ = services;

        // Oturum kapatılınca giriş ekranına geri dön.
        try
        {
            while (true)
            {
                using (var loginScope = services.CreateScope())
                {
                    using var login = ActivatorUtilities.CreateInstance<LoginForm>(loginScope.ServiceProvider);
                    if (login.ShowDialog() != DialogResult.OK)
                        return;
                }

                using var main = ActivatorUtilities.CreateInstance<MainForm>(services);
                Application.Run(main);

                if (!main.LogoutRequested)
                    return;

                services.GetRequiredService<ProcureFlow.Business.Common.UserSession>().SignOut();
            }
        }
        catch (Exception ex)
        {
            ErrorLog.Write(ex);
            Messages.ShowError(null, ex);
        }
    }

    private static void ConfigureCulture()
    {
        var turkish = new CultureInfo("tr-TR");
        CultureInfo.DefaultThreadCurrentCulture = turkish;
        CultureInfo.DefaultThreadCurrentUICulture = turkish;
        Thread.CurrentThread.CurrentCulture = turkish;
        Thread.CurrentThread.CurrentUICulture = turkish;
    }

    /// <summary>
    /// Ayarlar sırasıyla appsettings.example.json → appsettings.json → PROCUREFLOW_ ortam değişkenlerinden okunur.
    /// Gizli bilgiler (API anahtarı) yalnızca git'e eklenmeyen appsettings.json veya ortam değişkenlerinde tutulur.
    /// </summary>
    private static IConfiguration BuildConfiguration() =>
        new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.example.json", optional: true)
            .AddJsonFile("appsettings.json", optional: true)
            .AddJsonFile(DatabaseSetupForm.UserSettingsPath, optional: true)
            .AddEnvironmentVariables("PROCUREFLOW_")
            .Build();

    private static ServiceProvider BuildServices(IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("ProcureFlow")
                               ?? throw new InvalidOperationException("ProcureFlow bağlantı dizesi bulunamadı (appsettings.json).");

        var services = new ServiceCollection();
        services.AddSingleton(configuration);
        services.AddProcureFlow(connectionString, ReadAiOptions(configuration), ReadEmailOptions(configuration));
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    /// <summary>"Email" bölümü; parola için PROCUREFLOW_Email__Password ortam değişkeni önerilir.</summary>
    private static ProcureFlow.Business.Email.EmailOptions ReadEmailOptions(IConfiguration configuration)
    {
        var options = new ProcureFlow.Business.Email.EmailOptions
        {
            Enabled = bool.TryParse(configuration["Email:Enabled"], out var enabled) && enabled,
            Host = configuration["Email:Host"],
            UserName = configuration["Email:UserName"],
            Password = configuration["Email:Password"],
            FromAddress = configuration["Email:FromAddress"]
        };
        if (int.TryParse(configuration["Email:Port"], out var port)) options.Port = port;
        if (bool.TryParse(configuration["Email:UseSsl"], out var ssl)) options.UseSsl = ssl;
        if (configuration["Email:FromName"] is { Length: > 0 } name) options.FromName = name;
        return options;
    }

    private static ProcureFlow.Business.Ai.AiOptions ReadAiOptions(IConfiguration configuration)
    {
        var options = new ProcureFlow.Business.Ai.AiOptions { ApiKey = configuration["Ai:ApiKey"] };
        if (configuration["Ai:Model"] is { Length: > 0 } model) options.Model = model;
        if (configuration["Ai:Endpoint"] is { Length: > 0 } endpoint) options.Endpoint = endpoint;
        if (int.TryParse(configuration["Ai:TimeoutSeconds"], out var timeout)) options.TimeoutSeconds = timeout;
        return options;
    }

    private static bool InitializeDatabase(IServiceProvider services, IConfiguration configuration, out Exception? error)
    {
        error = null;
        SplashScreenManager.ShowDefaultWaitForm("ProcureFlow", "Veritabanı hazırlanıyor...");
        try
        {
            using var scope = services.CreateScope();
            var seed = !bool.TryParse(configuration["App:SeedDemoData"], out var value) || value;
            scope.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync(seed).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            error = ex;
        }
        finally
        {
            SplashScreenManager.CloseDefaultWaitForm();
        }

        if (error is null)
            return true;

        ErrorLog.Write(error);
        return false;
    }
}
