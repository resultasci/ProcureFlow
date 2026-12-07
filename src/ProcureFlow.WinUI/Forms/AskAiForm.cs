using DevExpress.XtraEditors;
using DevExpress.XtraLayout;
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
        ClientSize = new Size(600, 330 + examples.Count * 30);
        IconOptions.SvgImage = Icons.Get(Icons.Ai);

        var intro = new LabelControl
        {
            AutoSizeMode = LabelAutoSizeMode.Vertical, AllowHtmlString = true,
            Text = "Satın alma verileriniz hakkında Türkçe bir soru yazın. Yapay zeka yalnızca <b>yetkinizin olduğu</b> hazır raporlara bakar; " +
                   "veritabanına doğrudan erişemez ve kişi adları gönderilmez."
        };
        intro.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
        _question.Properties.MaxLength = 500;
        _question.Properties.NullValuePrompt = "ör. Bu yıl en çok hangi tedarikçiden alım yaptık?";
        _question.Properties.NullValuePromptShowForEmptyValue = true;

        var layout = new LayoutControl { Dock = DockStyle.Fill };
        layout.BeginUpdate();
        layout.Root.AddItem(string.Empty, intro).TextVisible = false;
        var questionItem = layout.Root.AddItem(string.Empty, _question);
        questionItem.TextVisible = false;
        questionItem.SizeConstraintsType = SizeConstraintsType.Custom;
        questionItem.MinSize = new Size(100, 70);
        questionItem.MaxSize = new Size(0, 70);

        var group = layout.Root.AddGroup("Örnek sorular (tıklayınca kutuya yazılır)");
        foreach (var example in examples)
        {
            var link = new HyperlinkLabelControl { Text = example, Cursor = Cursors.Hand };
            link.HyperlinkClick += (_, _) => { _question.Text = example; _question.Focus(); };
            group.AddItem(string.Empty, link).TextVisible = false;
        }
        if (!configured)
        {
            var warning = new LabelControl { Text = "Yapay zeka anahtarı ayarlanmamış; soru gönderilirse ayar yönergesi gösterilir.", AutoSizeMode = LabelAutoSizeMode.Vertical };
            warning.Appearance.ForeColor = StatusColors.Orange;
            layout.Root.AddItem(string.Empty, warning).TextVisible = false;
        }
        layout.Root.AddItem(new EmptySpaceItem());
        layout.EndUpdate();

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 52, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(10, 8, 10, 8) };
        var cancel = new SimpleButton { Text = "Vazgeç", Size = new Size(110, 34), DialogResult = DialogResult.Cancel, Margin = new Padding(6, 0, 0, 0) };
        var ask = new SimpleButton { Text = "Sor", Size = new Size(120, 34), Margin = new Padding(6, 0, 0, 0) };
        ask.ImageOptions.SvgImage = Icons.Get(Icons.Ai);
        ask.ImageOptions.SvgImageSize = new Size(16, 16);
        ask.Appearance.FontStyleDelta = FontStyle.Bold;
        ask.Click += (_, _) =>
        {
            if (Question.Length < 5) { Messages.Warning(this, "Lütfen sorunuzu yazın."); return; }
            DialogResult = DialogResult.OK;
        };
        buttons.Controls.AddRange([cancel, ask]);
        CancelButton = cancel;

        Controls.Add(layout);
        Controls.Add(buttons);
        Shown += (_, _) => _question.Focus();
    }

    public string Question => _question.Text.Trim();
}
