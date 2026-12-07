using DevExpress.XtraEditors;
using ProcureFlow.WinUI.Infrastructure;

namespace ProcureFlow.WinUI.Forms;

/// <summary>Yapay zekaya doğal dille soru sorma penceresi; role uygun örnek sorular tek tıkla seçilebilir.</summary>
public sealed class AskAiForm : XtraForm
{
    private readonly MemoEdit _question = new();

    public AskAiForm(IReadOnlyList<string> examples, bool configured)
    {
        Text = "Yapay Zekaya Sor";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = MaximizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(560, 250 + examples.Count * 24);
        IconOptions.SvgImage = Icons.Get(Icons.Ai);

        var intro = new LabelControl
        {
            AutoSizeMode = LabelAutoSizeMode.Vertical, AllowHtmlString = true,
            Location = new Point(16, 14), Width = 528,
            Text = "Satın alma verileriniz hakkında Türkçe bir soru yazın. Yapay zeka yalnızca <b>yetkinizin olduğu</b> hazır raporlara bakar; " +
                   "veritabanına doğrudan erişemez ve kişi adları gönderilmez."
        };
        _question.Location = new Point(16, 64);
        _question.Size = new Size(528, 64);
        _question.Properties.MaxLength = 500;
        _question.Properties.NullValuePrompt = "ör. Bu yıl en çok hangi tedarikçiden alım yaptık?";
        _question.Properties.NullValuePromptShowForEmptyValue = true;

        var examplesCaption = new LabelControl { Text = "Örnek sorular:", Location = new Point(16, 140) };
        examplesCaption.Appearance.ForeColor = StatusColors.Muted;
        Controls.AddRange([intro, _question, examplesCaption]);

        var y = 162;
        foreach (var example in examples)
        {
            var link = new HyperlinkLabelControl { Text = example, Location = new Point(24, y), Cursor = Cursors.Hand };
            link.HyperlinkClick += (_, _) => { _question.Text = example; _question.Focus(); };
            Controls.Add(link);
            y += 24;
        }

        if (!configured)
        {
            var warning = new LabelControl { Text = "Yapay zeka anahtarı ayarlanmamış; soru gönderilirse ayar yönergesi gösterilir.", Location = new Point(16, y + 6) };
            warning.Appearance.ForeColor = StatusColors.Orange;
            Controls.Add(warning);
        }

        var ask = new SimpleButton { Text = "Sor", Size = new Size(110, 32), Location = new Point(ClientSize.Width - 236, ClientSize.Height - 46) };
        ask.ImageOptions.SvgImage = Icons.Get(Icons.Ai);
        ask.ImageOptions.SvgImageSize = new Size(16, 16);
        ask.Appearance.FontStyleDelta = FontStyle.Bold;
        ask.Click += (_, _) =>
        {
            if (Question.Length < 5) { Messages.Warning(this, "Lütfen sorunuzu yazın."); return; }
            DialogResult = DialogResult.OK;
        };
        var cancel = new SimpleButton { Text = "Vazgeç", Size = new Size(110, 32), Location = new Point(ClientSize.Width - 118, ClientSize.Height - 46), DialogResult = DialogResult.Cancel };
        Controls.AddRange([ask, cancel]);
        CancelButton = cancel;
        Shown += (_, _) => _question.Focus();
    }

    public string Question => _question.Text.Trim();
}
