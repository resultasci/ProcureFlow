using DevExpress.XtraEditors;
using DevExpress.XtraSplashScreen;
using Microsoft.Extensions.DependencyInjection;
using ProcureFlow.Business.Ai;
using ProcureFlow.Business.Common;

namespace ProcureFlow.WinUI.Infrastructure;

/// <summary>
/// Ana pencerede sayfa olarak açılan tüm ekranların soyut atası. Araç çubuğu, klavye kısayolları,
/// yükleme göstergesi ve merkezi hata yönetimi burada; alt sınıflar yalnızca kendi ekranını kurar.
/// </summary>
public abstract class ModuleBase : XtraUserControl
{
    private readonly FlowLayoutPanel _toolbar;
    private readonly Dictionary<Keys, SimpleButton> _shortcuts = new();
    private int _busyCount;
    private IOverlaySplashScreenHandle? _overlay;

    protected ModuleBase(IServiceProvider services)
    {
        Services = services;
        Dock = DockStyle.Fill;
        Padding = new Padding(16, 4, 16, 12);

        _toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Padding = new Padding(0, 0, 0, 10)
        };
        Controls.Add(_toolbar);
    }

    /// <summary>Bu ekranın kendi DI kapsamındaki servisler (ekran kapanınca kapsam da kapanır).</summary>
    protected IServiceProvider Services { get; }

    protected UserSession Session => Services.GetRequiredService<UserSession>();

    protected T Get<T>() where T : notnull => Services.GetRequiredService<T>();

    /// <summary>Seçili kaydın hareket geçmişini (kalemleri ve imzalarıyla) pencerede gösterir.</summary>
    protected async Task ShowHistoryAsync(string entityType, int entityId, string title)
    {
        var entries = await Get<ProcureFlow.Business.Auditing.AuditService>().GetTimelineAsync(entityType, entityId);
        using var form = new ProcureFlow.WinUI.Forms.AuditTimelineForm(title, entries);
        form.ShowDialog(FindForm());
    }

    /// <summary>Belgenin eklerini (PDF, tarama, irsaliye…) yönetme penceresini açar.</summary>
    protected Task ShowAttachmentsAsync(string entityType, int entityId, string title)
    {
        using var form = new ProcureFlow.WinUI.Forms.AttachmentsForm(Get<ProcureFlow.Business.Services.AttachmentService>(), entityType, entityId, title);
        form.ShowDialog(FindForm());
        return Task.CompletedTask;
    }

    /// <summary>Başka bir ekranın açılmasını ister (ör. dashboard kartından talepler ekranına geçiş).</summary>
    public event Action<Type>? OpenModuleRequested;

    protected void RequestOpen<TModule>() where TModule : ModuleBase => OpenModuleRequested?.Invoke(typeof(TModule));

    /// <summary>
    /// Yapay zeka çıktısının ana pencerenin sağ panelinde gösterilmesini ister. Dinleyen yoksa
    /// (ekran tek başına barındırılıyorsa) çıktı ayrı pencerede açılır.
    /// </summary>
    public event Action<string, string, Func<CancellationToken, Task<string>>>? AiPanelRequested;

    public abstract string Caption { get; }
    public abstract string IconKey { get; }

    /// <summary>Sayfa başlığının altında gösterilen kısa açıklama.</summary>
    public virtual string Description => string.Empty;

    /// <summary>Ekran verilerini (yeniden) yükler.</summary>
    public abstract Task LoadDataAsync();

    /// <summary>Ekran yeniden öne geldiğinde verileri tazeler (başka ekranda yapılan değişiklikler görünsün).</summary>
    public async Task RefreshAsync()
    {
        if (!IsHandleCreated) return;
        await RunAsync(LoadDataAsync);
        ApplyPendingFocus();
    }

    protected override async void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        // Araç çubuğu her zaman en üstte, içerik altında kalsın.
        _toolbar.SendToBack();
        await RunAsync(LoadDataAsync);
        _loaded = true;
        ApplyPendingFocus();
    }

    private bool _loaded;
    private int? _pendingFocusId;

    /// <summary>
    /// Bildirimden gelindiğinde ilgili kaydı seçer. Veriler henüz yüklenmediyse yükleme bitince uygulanır.
    /// </summary>
    public void ShowEntity(int id)
    {
        _pendingFocusId = id;
        if (_loaded) ApplyPendingFocus();
    }

    /// <summary>Ekranın ana listesinde kaydı odaklar; destekleyen ekranlar geçersiz kılar.</summary>
    protected virtual bool FocusEntity(int id) => false;

    private void ApplyPendingFocus()
    {
        if (_pendingFocusId is { } id && FocusEntity(id)) _pendingFocusId = null;
    }

    /// <summary>Araç çubuğuna düğme ekler; isteğe bağlı klavye kısayolu ipucunda da gösterilir.</summary>
    protected SimpleButton AddButton(string text, string iconKey, Func<Task> action, string? toolTip = null,
        bool showOverlay = true, Keys shortcut = Keys.None, bool primary = false)
    {
        var button = new SimpleButton
        {
            Text = text,
            AutoSize = true,
            MinimumSize = new Size(0, 32),
            Margin = new Padding(0, 0, 6, 0),
            Padding = new Padding(6, 0, 6, 0)
        };
        if (primary)
            button.Appearance.FontStyleDelta = FontStyle.Bold;

        var tip = toolTip ?? string.Empty;
        if (shortcut != Keys.None)
        {
            _shortcuts[shortcut] = button;
            tip = (tip.Length > 0 ? tip + "\n" : string.Empty) + "Kısayol: " + ShortcutText(shortcut);
        }
        button.ToolTip = tip;

        button.ImageOptions.SvgImage = Icons.Get(iconKey);
        button.ImageOptions.SvgImageSize = new Size(16, 16);
        button.Click += async (_, _) => await RunAsync(action, showOverlay: showOverlay);
        _toolbar.Controls.Add(button);
        return button;
    }

    private static string ShortcutText(Keys keys)
    {
        var parts = new List<string>();
        if (keys.HasFlag(Keys.Control)) parts.Add("Ctrl");
        if (keys.HasFlag(Keys.Shift)) parts.Add("Shift");
        if (keys.HasFlag(Keys.Alt)) parts.Add("Alt");
        parts.Add((keys & Keys.KeyCode).ToString());
        return string.Join("+", parts);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (_shortcuts.TryGetValue(keyData, out var button) && button.Enabled && button.Visible)
        {
            button.PerformClick();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    /// <summary>
    /// Yapay zeka çıktısını üretip gösterir. Anahtar tanımlı değilse kullanıcıya nasıl tanımlayacağı anlatılır.
    /// </summary>
    protected Task ShowAiResultAsync(string title, Func<AiAssistantService, CancellationToken, Task<string>> generate)
    {
        var assistant = Get<AiAssistantService>();
        if (!assistant.IsConfigured)
            throw new AiNotConfiguredException();

        Func<CancellationToken, Task<string>> run = ct => generate(assistant, ct);
        if (AiPanelRequested is { } panel)
        {
            panel(title, assistant.ProviderName, run);
            return Task.CompletedTask;
        }

        using var form = new AiResultForm(title, assistant.ProviderName, run);
        form.ShowDialog(FindForm());
        return Task.CompletedTask;
    }

    protected void AddToolbarSeparator()
        => _toolbar.Controls.Add(new Label { Width = 12, Height = 1 });

    protected void AddToolbarControl(Control control)
    {
        control.Margin = new Padding(0, 5, 6, 0);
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
    /// Başarı mesajı, kullanıcıyı durdurmadan köşede beliren bir bildirimle verilir.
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
                Messages.Toast(FindForm(), successMessage);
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
