using DevExpress.XtraEditors;
using DevExpress.XtraSplashScreen;
using Microsoft.Extensions.DependencyInjection;
using ProcureFlow.Business.Ai;
using ProcureFlow.Business.Common;

namespace ProcureFlow.WinUI.Infrastructure;

/// <summary>
/// Ana pencerede sekme olarak açılan tüm ekranların soyut atası. Araç çubuğu, yükleme göstergesi
/// ve merkezi hata yönetimi burada; alt sınıflar yalnızca kendi ekranını kurar.
/// </summary>
public abstract class ModuleBase : XtraUserControl
{
    private readonly FlowLayoutPanel _toolbar;
    private int _busyCount;
    private IOverlaySplashScreenHandle? _overlay;

    protected ModuleBase(IServiceProvider services)
    {
        Services = services;
        Dock = DockStyle.Fill;
        Padding = new Padding(8);

        _toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Padding = new Padding(0, 0, 0, 6)
        };
        Controls.Add(_toolbar);
    }

    /// <summary>Bu ekranın kendi DI kapsamındaki servisler (ekran kapanınca kapsam da kapanır).</summary>
    protected IServiceProvider Services { get; }

    protected UserSession Session => Services.GetRequiredService<UserSession>();

    protected T Get<T>() where T : notnull => Services.GetRequiredService<T>();

    /// <summary>Başka bir ekranın açılmasını ister (ör. dashboard kartından talepler ekranına geçiş).</summary>
    public event Action<Type>? OpenModuleRequested;

    protected void RequestOpen<TModule>() where TModule : ModuleBase => OpenModuleRequested?.Invoke(typeof(TModule));

    public abstract string Caption { get; }
    public abstract string IconKey { get; }

    /// <summary>Ekran verilerini (yeniden) yükler.</summary>
    public abstract Task LoadDataAsync();

    protected override async void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        // Araç çubuğu her zaman en üstte, içerik altında kalsın.
        _toolbar.SendToBack();
        await RunAsync(LoadDataAsync);
    }

    protected SimpleButton AddButton(string text, string iconKey, Func<Task> action, string? toolTip = null, bool showOverlay = true)
    {
        var button = new SimpleButton
        {
            Text = text,
            AutoSize = true,
            Margin = new Padding(0, 0, 6, 0),
            ToolTip = toolTip ?? string.Empty
        };
        button.ImageOptions.SvgImage = Icons.Get(iconKey);
        button.ImageOptions.SvgImageSize = new Size(16, 16);
        button.Click += async (_, _) => await RunAsync(action, showOverlay: showOverlay);
        _toolbar.Controls.Add(button);
        return button;
    }

    /// <summary>
    /// Yapay zeka çıktısını ayrı pencerede üretip gösterir. Anahtar tanımlı değilse pencere açılmadan
    /// kullanıcıya nasıl tanımlayacağı anlatılır.
    /// </summary>
    protected Task ShowAiResultAsync(string title, Func<AiAssistantService, CancellationToken, Task<string>> generate)
    {
        var assistant = Get<AiAssistantService>();
        if (!assistant.IsConfigured)
            throw new AiNotConfiguredException();

        using var form = new AiResultForm(title, assistant.ProviderName, ct => generate(assistant, ct));
        form.ShowDialog(FindForm());
        return Task.CompletedTask;
    }

    protected void AddToolbarSeparator()
        => _toolbar.Controls.Add(new Label { Width = 12, Height = 1 });

    protected void AddToolbarControl(Control control)
    {
        control.Margin = new Padding(0, 2, 6, 0);
        _toolbar.Controls.Add(control);
    }

    /// <summary>
    /// Ekranın tüm işlemleri bu kilit üzerinden sıraya girer. Her ekranın tek bir DbContext'i vardır ve
    /// DbContext aynı anda iki sorguyu desteklemez; örneğin liste yüklenirken satır seçimi değişip ikinci bir
    /// yükleme tetiklenirse, ikincisi birincinin bitmesini bekler.
    /// </summary>
    private readonly SemaphoreSlim _operationGate = new(1, 1);

    /// <summary>
    /// İşlemi yükleme göstergesiyle çalıştırır; hataları kullanıcıya uygun mesajla gösterir.
    /// Olay işleyicilerinden çağrılır; bir işlem içinden tekrar çağrılmamalıdır (sıra kilidi yeniden girişli değildir).
    /// </summary>
    protected async Task<bool> RunAsync(Func<Task> action, string? successMessage = null, bool showOverlay = true)
    {
        await _operationGate.WaitAsync();
        if (IsDisposed)
            return false;

        if (showOverlay) BeginBusy();
        try
        {
            await action();
            if (showOverlay) EndBusy();
            if (successMessage is not null)
                Messages.Info(FindForm(), successMessage);
            return true;
        }
        catch (Exception ex)
        {
            if (showOverlay) EndBusy();
            Messages.ShowError(FindForm(), ex);
            return false;
        }
        finally
        {
            _operationGate.Release();
        }
    }

    private void BeginBusy()
    {
        if (_busyCount++ == 0 && IsHandleCreated && Visible)
            _overlay = SplashScreenManager.ShowOverlayForm(this);
    }

    private void EndBusy()
    {
        if (--_busyCount > 0) return;
        _busyCount = 0;
        if (_overlay is not null)
        {
            SplashScreenManager.CloseOverlayForm(_overlay);
            _overlay = null;
        }
    }
}
