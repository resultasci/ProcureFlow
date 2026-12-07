using System.Text;
using System.Text.RegularExpressions;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;

namespace ProcureFlow.WinUI.Infrastructure;

/// <summary>
/// Yapay zeka çıktısını gösteren bileşen. Ana pencerenin sağ panelinde ya da ayrı bir pencerede kullanılır.
/// Yanıt arka planda üretilirken ilerleme göstergesi görünür; Markdown biçimli yanıt DevExpress HTML
/// biçimlendirmesine çevrilerek okunaklı gösterilir.
/// </summary>
public class AiResultView : XtraUserControl
{
    private readonly XtraScrollableControl _scroll = new() { Dock = DockStyle.Fill, Padding = new Padding(18, 12, 18, 12) };
    private readonly LabelControl _content = new();
    private readonly LabelControl _caption = new();
    private readonly LabelControl _provider = new();
    private readonly PanelControl _loading = new() { Dock = DockStyle.Fill, BorderStyle = BorderStyles.NoBorder };
    private readonly SimpleButton _regenerate;
    private readonly SimpleButton _copy;
    private Func<CancellationToken, Task<string>>? _generate;
    private CancellationTokenSource _cts = new();
    private string _raw = string.Empty;

    public AiResultView()
    {
        var header = new PanelControl { Dock = DockStyle.Top, Height = 100, BorderStyle = BorderStyles.NoBorder, Padding = new Padding(14, 10, 8, 6) };
        var icon = new PictureEdit { Dock = DockStyle.Left, Width = 40, BorderStyle = BorderStyles.NoBorder };
        icon.Properties.ShowMenu = false;
        icon.Properties.SizeMode = PictureSizeMode.Zoom;
        icon.SvgImage = Icons.Get(Icons.Ai);

        var close = new SimpleButton { Dock = DockStyle.Right, Width = 34, PaintStyle = DevExpress.XtraEditors.Controls.PaintStyles.Light, ToolTip = "Paneli kapat (Esc)" };
        close.ImageOptions.SvgImage = Icons.Get(Icons.Close);
        close.ImageOptions.SvgImageSize = new Size(16, 16);
        close.Click += (_, _) => CloseRequested?.Invoke();
        CloseButton = close;

        var titles = new PanelControl { Dock = DockStyle.Fill, BorderStyle = BorderStyles.NoBorder, Padding = new Padding(10, 0, 0, 0) };
        _caption.Dock = DockStyle.Top;
        _caption.AutoSizeMode = LabelAutoSizeMode.Vertical;
        _caption.Appearance.Font = new Font("Segoe UI Semibold", 11.5f);
        _caption.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
        _provider.Dock = DockStyle.Top;
        _provider.AutoSizeMode = LabelAutoSizeMode.Vertical;
        _provider.Appearance.BindForeColor(() => StatusColors.Muted);
        titles.Controls.Add(_provider);
        titles.Controls.Add(_caption);
        header.Controls.Add(titles);
        header.Controls.Add(icon);
        header.Controls.Add(close);

        _content.AllowHtmlString = true;
        _content.Dock = DockStyle.Top;
        _content.AutoSizeMode = LabelAutoSizeMode.Vertical;
        _content.Appearance.Font = new Font("Segoe UI", 10.5f);
        _content.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
        _scroll.AutoScroll = true;
        _scroll.Controls.Add(_content);

        var progress = new MarqueeProgressBarControl { Size = new Size(260, 18) };
        var wait = new LabelControl { Text = "Yapay zeka verileri analiz ediyor..." };
        _loading.Controls.AddRange(new Control[] { progress, wait });
        _loading.Resize += (_, _) =>
        {
            progress.Location = new Point((_loading.Width - progress.Width) / 2, _loading.Height / 2 - 20);
            wait.Location = new Point((_loading.Width - wait.Width) / 2, _loading.Height / 2 + 6);
        };

        var footer = new PanelControl { Dock = DockStyle.Bottom, Height = 104, BorderStyle = BorderStyles.NoBorder, Padding = new Padding(14, 6, 14, 12) };
        var disclaimer = new LabelControl
        {
            Text = "Bu metin yapay zeka tarafından sistemdeki verilerden üretilmiştir ve karar desteği amaçlıdır; " +
                   "son karar kullanıcıya aittir.",
            Dock = DockStyle.Top,
            AutoSizeMode = LabelAutoSizeMode.Vertical
        };
        disclaimer.Appearance.BindForeColor(() => StatusColors.Muted);
        disclaimer.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;

        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 34, WrapContents = false, Padding = Padding.Empty };
        _regenerate = Button("Yeniden Oluştur", Icons.Refresh);
        _copy = Button("Kopyala", Icons.Copy);
        _regenerate.Margin = new Padding(0, 0, 8, 0);
        _copy.Margin = Padding.Empty;
        bar.Controls.AddRange(new Control[] { _regenerate, _copy });
        footer.Controls.Add(disclaimer);
        footer.Controls.Add(bar);

        Controls.Add(_scroll);
        Controls.Add(_loading);
        Controls.Add(header);
        Controls.Add(footer);
        _loading.BringToFront();

        _regenerate.Click += async (_, _) => await GenerateAsync();
        _copy.Click += (_, _) =>
        {
            if (_raw.Length == 0) return;
            Clipboard.SetText(_raw);
            Messages.Toast(FindForm(), "Metin panoya kopyalandı.", "Kopyalandı");
        };
    }

    /// <summary>Kapat düğmesine basıldığında (ya da Esc) tetiklenir.</summary>
    public event Action? CloseRequested;

    public SimpleButton CloseButton { get; }

    /// <summary>Yeni bir analiz başlatır; önceki istek varsa iptal edilir.</summary>
    public Task ShowAsync(string title, string providerName, Func<CancellationToken, Task<string>> generate)
    {
        _caption.Text = title;
        _provider.Text = $"{providerName} ile üretildi";
        _generate = generate;
        return GenerateAsync();
    }

    /// <summary>Devam eden isteği iptal eder (panel kapatılınca).</summary>
    public void Cancel() => _cts.Cancel();

    private static SimpleButton Button(string text, string icon)
    {
        var b = new SimpleButton { Text = text, AutoSize = true, MinimumSize = new Size(100, 32) };
        b.ImageOptions.SvgImage = Icons.Get(icon);
        b.ImageOptions.SvgImageSize = new Size(16, 16);
        return b;
    }

    private async Task GenerateAsync()
    {
        if (_generate is null) return;
        _cts.Cancel();
        _cts = new CancellationTokenSource();
        var token = _cts.Token;

        SetLoading(true);
        try
        {
            var raw = await _generate(token);
            if (token.IsCancellationRequested) return;
            _raw = raw;
            _content.Text = MarkdownToHtml(_raw);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return;
        }
        catch (Exception ex)
        {
            _raw = string.Empty;
            _content.Text = "<color=firebrick><b>Yapay zeka yanıtı alınamadı.</b></color><br>" + Escape(ex.Message).Replace("\n", "<br>");
            if (ex is not ProcureFlow.Business.Common.BusinessRuleException)
                ErrorLog.Write(ex);
        }
        if (!IsDisposed) SetLoading(false);
    }

    private void SetLoading(bool loading)
    {
        _loading.Visible = loading;
        _scroll.Visible = !loading;
        _regenerate.Enabled = !loading;
        _copy.Enabled = !loading && _raw.Length > 0;
        if (!loading) _scroll.ScrollControlIntoView(_content);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _cts.Cancel();
        base.Dispose(disposing);
    }

    // --------------------------------------------------------------- Markdown → DevExpress HTML

    private static readonly Regex Bold = new(@"\*\*(.+?)\*\*", RegexOptions.Compiled);
    private static readonly Regex Italic = new(@"(?<![\*\w])\*(?!\s)(.+?)(?<!\s)\*(?![\*\w])", RegexOptions.Compiled);

    /// <summary>Başlık, madde ve kalın/italik içeren basit Markdown metnini etiket HTML'ine çevirir.</summary>
    internal static string MarkdownToHtml(string markdown)
    {
        var html = new StringBuilder();
        foreach (var rawLine in markdown.Replace("\r", string.Empty).Split('\n'))
        {
            var line = rawLine.TrimEnd();
            var trimmed = line.TrimStart();

            if (trimmed.StartsWith('#'))
            {
                var text = Inline(trimmed.TrimStart('#').Trim());
                var size = trimmed.StartsWith("###") ? "+1" : "+3";
                if (html.Length > 0 && !html.ToString().EndsWith("<br><br>")) html.Append("<br>");
                html.Append($"<size={size}><b><color=#3A7BD5>{text}</color></b></size><br>");
                continue;
            }

            if (trimmed.StartsWith("- ") || trimmed.StartsWith("* ") || trimmed.StartsWith("• "))
            {
                var indent = line.Length - trimmed.Length >= 2 ? "        " : "   ";
                html.Append($"{indent}•  {Inline(trimmed[2..].Trim())}<br>");
                continue;
            }

            if (line.Length == 0 && (html.Length == 0 || html.ToString().EndsWith("<br><br>"))) continue;
            html.Append(Inline(line)).Append("<br>");
        }
        return html.ToString().TrimEnd();
    }

    private static string Inline(string text)
    {
        text = Escape(text);
        text = Bold.Replace(text, "<b>$1</b>");
        return Italic.Replace(text, "<i>$1</i>");
    }

    // DevExpress HTML biçimlendirmesinde etiket sanılmaması için açılı ayraçlar benzer karakterlerle değiştirilir.
    private static string Escape(string text) => text.Replace("<", "‹").Replace(">", "›");
}
