using DevExpress.XtraEditors;

namespace ProcureFlow.WinUI.Infrastructure;

/// <summary>
/// Yapay zeka çıktısını ayrı bir pencerede gösterir. Ana pencere dışında (ör. bir diyalog içinden)
/// kullanılır; ana pencerede aynı içerik sağdaki yapay zeka panelinde açılır.
/// </summary>
public class AiResultForm : XtraForm
{
    private readonly AiResultView _view = new() { Dock = DockStyle.Fill };
    private readonly string _title;
    private readonly string _provider;
    private readonly Func<CancellationToken, Task<string>> _generate;

    public AiResultForm(string title, string providerName, Func<CancellationToken, Task<string>> generate)
    {
        _title = title;
        _provider = providerName;
        _generate = generate;

        Text = title;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        ClientSize = new Size(760, 640);
        MinimumSize = new Size(520, 420);
        IconOptions.SvgImage = Icons.Get(Icons.Ai);
        KeyPreview = true;

        Controls.Add(_view);
        _view.CloseRequested += Close;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        Shown += async (_, _) => await _view.ShowAsync(_title, _provider, _generate);
        FormClosed += (_, _) => _view.Cancel();
    }
}
