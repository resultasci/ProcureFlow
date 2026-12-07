using System.Text;
using System.Text.RegularExpressions;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;

namespace ProcureFlow.WinUI.Infrastructure;

/// <summary>
/// Yapay zeka çıktısını gösteren pencere. Yanıt arka planda üretilirken ilerleme göstergesi görünür;
/// Markdown biçimli yanıt DevExpress HTML biçimlendirmesine çevrilerek okunaklı gösterilir.
/// </summary>
public class AiResultForm : XtraForm
{
    private readonly Func<CancellationToken, Task<string>> _generate;
    private readonly CancellationTokenSource _cts = new();
    private readonly XtraScrollableControl _scroll = new() { Dock = DockStyle.Fill, Padding = new Padding(18, 12, 18, 12) };
    private readonly LabelControl _content = new();
    private readonly PanelControl _loading = new() { Dock = DockStyle.Fill, BorderStyle = BorderStyles.NoBorder };
    private readonly SimpleButton _regenerate;
    private readonly SimpleButton _copy;
    private string _raw = string.Empty;

    public AiResultForm(string title, string providerName, Func<CancellationToken, Task<string>> generate)
    {
        _generate = generate;
        Text = title;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        ClientSize = new Size(760, 640);
        MinimumSize = new Size(520, 420);
        IconOptions.SvgImage = Icons.Get(Icons.Ai);

        // Yerleşim tamamen Dock ile kurulur; böylece DPI ölçeklemesinde ve yeniden boyutlandırmada bozulmaz.
        var header = new PanelControl { Dock = DockStyle.Top, Height = 76, BorderStyle = BorderStyles.NoBorder, Padding = new Padding(14, 10, 14, 6) };
        var icon = new PictureEdit { Dock = DockStyle.Left, Width = 46, BorderStyle = BorderStyles.NoBorder };
        icon.Properties.ShowMenu = false;
        icon.Properties.SizeMode = PictureSizeMode.Zoom;
        icon.SvgImage = Icons.Get(Icons.Ai);
        var titles = new PanelControl { Dock = DockStyle.Fill, BorderStyle = BorderStyles.NoBorder, Padding = new Padding(10, 0, 0, 0) };
        var caption = new LabelControl { Text = title, Dock = DockStyle.Top, AutoSizeMode = LabelAutoSizeMode.Vertical };
        caption.Appearance.Font = new Font("Segoe UI Semibold", 13f);
        var provider = new LabelControl { Text = $"{providerName} ile üretildi", Dock = DockStyle.Top, AutoSizeMode = LabelAutoSizeMode.Vertical };
        provider.Appearance.ForeColor = Color.Gray;
        titles.Controls.Add(provider);
        titles.Controls.Add(caption);
        header.Controls.Add(titles);
        header.Controls.Add(icon);

        _content.AllowHtmlString = true;
        _content.Dock = DockStyle.Top;
        _content.AutoSizeMode = LabelAutoSizeMode.Vertical;
        _content.Appearance.Font = new Font("Segoe UI", 10.5f);
        _content.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
        _scroll.AutoScroll = true;
        _scroll.Controls.Add(_content);

        var progress = new MarqueeProgressBarControl { Size = new Size(320, 18) };
        var wait = new LabelControl { Text = "Yapay zeka verileri analiz ediyor, bu işlem birkaç saniye sürebilir..." };
        _loading.Controls.AddRange(new Control[] { progress, wait });
        _loading.Resize += (_, _) =>
        {
            progress.Location = new Point((_loading.Width - progress.Width) / 2, _loading.Height / 2 - 20);
            wait.Location = new Point((_loading.Width - wait.Width) / 2, _loading.Height / 2 + 6);
        };

        var footer = new PanelControl { Dock = DockStyle.Bottom, Height = 96, BorderStyle = BorderStyles.NoBorder, Padding = new Padding(14, 6, 14, 12) };
        var disclaimer = new LabelControl
        {
            Text = "Bu metin yapay zeka tarafından sistemdeki verilerden üretilmiştir ve karar desteği amaçlıdır; " +
                   "son karar kullanıcıya aittir. Önemli bilgileri kaynağından doğrulayın.",
            Dock = DockStyle.Top,
            AutoSizeMode = LabelAutoSizeMode.Vertical
        };
        disclaimer.Appearance.ForeColor = Color.Gray;
        disclaimer.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;

        var bar = new PanelControl { Dock = DockStyle.Bottom, Height = 34, BorderStyle = BorderStyles.NoBorder };
        _regenerate = Button("Yeniden Oluştur", Icons.Refresh);
        _copy = Button("Kopyala", Icons.Copy);
        var close = Button("Kapat", Icons.Cancel);
        close.Dock = DockStyle.Right;
        close.DialogResult = DialogResult.Cancel;
        var left = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Padding = Padding.Empty };
        _regenerate.Margin = new Padding(0, 0, 8, 0);
        _copy.Margin = Padding.Empty;
        left.Controls.AddRange(new Control[] { _regenerate, _copy });
        bar.Controls.Add(left);
        bar.Controls.Add(close);
        footer.Controls.Add(disclaimer);
        footer.Controls.Add(bar);

        Controls.Add(_scroll);
        Controls.Add(_loading);
        Controls.Add(header);
        Controls.Add(footer);
        _loading.BringToFront();
        CancelButton = close;

        _regenerate.Click += async (_, _) => await GenerateAsync();
        _copy.Click += (_, _) => { if (_raw.Length > 0) Clipboard.SetText(_raw); };
        Shown += async (_, _) => await GenerateAsync();
        FormClosed += (_, _) => _cts.Cancel();
    }

    private static SimpleButton Button(string text, string icon)
    {
        var b = new SimpleButton { Text = text, AutoSize = true, MinimumSize = new Size(100, 32) };
        b.ImageOptions.SvgImage = Icons.Get(icon);
        b.ImageOptions.SvgImageSize = new Size(16, 16);
        return b;
    }

    private async Task GenerateAsync()
    {
        SetLoading(true);
        try
        {
            _raw = await _generate(_cts.Token);
            _content.Text = MarkdownToHtml(_raw);
        }
        catch (OperationCanceledException) when (_cts.IsCancellationRequested)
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
                html.Append($"<size={size}><b><color=#1F5FA8>{text}</color></b></size><br>");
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
