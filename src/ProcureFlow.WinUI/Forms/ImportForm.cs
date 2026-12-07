using System.IO;
using DevExpress.XtraEditors;
using DevExpress.XtraGrid.Views.Grid;
using ProcureFlow.Business.Import;
using ProcureFlow.WinUI.Infrastructure;

namespace ProcureFlow.WinUI.Forms;

/// <summary>
/// Excel'den toplu içe aktarma sihirbazı: şablon indir → dosya seç → önizlemeyi incele → onayla.
/// Önizleme veritabanına hiçbir şey yazmaz; onayda yalnızca geçerli satırlar tek seferde kaydedilir.
/// </summary>
public sealed class ImportForm : XtraForm
{
    private readonly string _entityName;
    private readonly string _keyCaption;
    private readonly IReadOnlyList<ImportColumn> _columns;
    private readonly Func<ImportTable, bool, Task<ImportResult>> _import;
    private readonly Func<Task<IEnumerable<string>>> _categories;

    private readonly DevExpress.XtraGrid.GridControl _grid;
    private readonly GridView _view;
    private readonly LabelControl _file = new();
    private readonly LabelControl _summary = new();
    private readonly SimpleButton _apply = new();
    private ImportTable? _table;
    private ImportResult? _preview;

    public ImportForm(string title, string entityName, string keyCaption, IReadOnlyList<ImportColumn> columns,
        Func<ImportTable, bool, Task<ImportResult>> import, Func<Task<IEnumerable<string>>> categories)
    {
        _entityName = entityName;
        _keyCaption = keyCaption;
        _columns = columns;
        _import = import;
        _categories = categories;

        Text = title;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        Size = new Size(1080, 640);
        MinimumSize = new Size(820, 480);
        IconOptions.SvgImage = Icons.Get(Icons.Import);

        (_grid, _view) = GridSetup.CreateReadOnlyGrid(showFindPanel: false,
            emptyText: "Önizleme için bir Excel ya da CSV dosyası seçin. Sütun başlıklarını bilmiyorsanız önce boş şablonu indirin.");
        ConfigureGrid();
        Controls.Add(_grid);
        Controls.Add(BuildHeader());
        Controls.Add(BuildFooter());
        UpdateState();
    }

    /// <summary>İçe aktarma tamamlandıysa sonuç; ekran listeyi yenilemek için kullanır.</summary>
    public ImportResult? Result { get; private set; }

    private Control BuildHeader()
    {
        var panel = new PanelControl { Dock = DockStyle.Top, Height = 104, BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder };
        var required = string.Join(", ", _columns.Where(c => c.Required).Select(c => c.Header));
        var steps = new LabelControl
        {
            AutoSizeMode = LabelAutoSizeMode.None,
            Location = new Point(14, 10),
            Size = new Size(1040, 22),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            AllowHtmlString = true,
            Text = $"<b>1.</b> Boş şablonu indirip doldurun (zorunlu sütunlar: <b>{required}</b>)   " +
                   $"<b>2.</b> Dosyayı seçin   <b>3.</b> Önizlemeyi kontrol edip içe aktarın."
        };
        var hint = new LabelControl
        {
            AutoSizeMode = LabelAutoSizeMode.None,
            Location = new Point(14, 34),
            Size = new Size(1040, 22),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            Text = $"{_keyCaption} sistemde varsa kayıt güncellenir, yoksa eklenir. Boş bırakılan isteğe bağlı hücreler mevcut değeri değiştirmez."
        };
        hint.Appearance.ForeColor = StatusColors.Muted;
        panel.Controls.AddRange([steps, hint]);

        var template = new SimpleButton { Text = "Boş Şablon İndir", Location = new Point(14, 62), Size = new Size(180, 30) };
        template.ImageOptions.SvgImage = Icons.Get(Icons.Excel);
        template.ImageOptions.SvgImageSize = new Size(16, 16);
        template.Click += async (_, _) => await SafeAsync(DownloadTemplateAsync);

        var choose = new SimpleButton { Text = "Dosya Seç…", Location = new Point(202, 62), Size = new Size(140, 30) };
        choose.ImageOptions.SvgImage = Icons.Get(Icons.Import);
        choose.ImageOptions.SvgImageSize = new Size(16, 16);
        choose.Click += async (_, _) => await SafeAsync(ChooseFileAsync);

        _file.Location = new Point(356, 69);
        _file.Appearance.ForeColor = StatusColors.Muted;
        _file.Text = "Dosya seçilmedi";

        panel.Controls.AddRange([template, choose, _file]);
        return panel;
    }

    private Control BuildFooter()
    {
        var panel = new PanelControl { Dock = DockStyle.Bottom, Height = 52, BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder };
        _summary.Location = new Point(14, 18);
        _summary.AllowHtmlString = true;

        var close = new SimpleButton { Text = "Kapat", Size = new Size(100, 32), Anchor = AnchorStyles.Right | AnchorStyles.Top, DialogResult = DialogResult.Cancel };
        close.Location = new Point(panel.Width - 114, 10);
        _apply.Size = new Size(220, 32);
        _apply.Anchor = AnchorStyles.Right | AnchorStyles.Top;
        _apply.Location = new Point(panel.Width - 342, 10);
        _apply.Appearance.FontStyleDelta = FontStyle.Bold;
        _apply.ImageOptions.SvgImage = Icons.Get(Icons.Approve);
        _apply.ImageOptions.SvgImageSize = new Size(16, 16);
        _apply.Click += async (_, _) => await SafeAsync(ApplyAsync);
        CancelButton = close;

        panel.Controls.AddRange([_summary, _apply, close]);
        return panel;
    }

    private void ConfigureGrid()
    {
        _view.OptionsView.RowAutoHeight = true;
        _view.Number(nameof(ImportRow.RowNumber), "Satır", "n0", 60);
        _view.Text(nameof(ImportRow.Key), _keyCaption, 120);
        _view.Text(nameof(ImportRow.Name), "Ad", 240);
        var action = _view.Text(nameof(ImportRow.ActionText), "Sonuç", 150);
        var message = _view.Text(nameof(ImportRow.Message), "Ayrıntı", 480);
        var memo = new DevExpress.XtraEditors.Repository.RepositoryItemMemoEdit { WordWrap = true };
        _grid.RepositoryItems.Add(memo);
        message.ColumnEdit = memo;

        _view.RowCellStyle += (_, e) =>
        {
            if (_view.GetRow(e.RowHandle) is not ImportRow row) return;
            if (e.Column == action)
            {
                e.Appearance.FontStyleDelta = FontStyle.Bold;
                e.Appearance.ForeColor = row.Action switch
                {
                    ImportAction.Eklenecek => StatusColors.Green,
                    ImportAction.Guncellenecek => StatusColors.Blue,
                    ImportAction.Hatali => StatusColors.Red,
                    _ => StatusColors.Muted
                };
            }
            else if (row.Action == ImportAction.DegisiklikYok)
                e.Appearance.ForeColor = StatusColors.Muted;
            else if (row.Action == ImportAction.Hatali && e.Column == message)
                e.Appearance.ForeColor = StatusColors.Red;
        };
    }

    private async Task DownloadTemplateAsync()
    {
        using var dialog = new SaveFileDialog
        {
            Filter = "Excel Çalışma Kitabı (*.xlsx)|*.xlsx",
            FileName = $"{_entityName}_sablonu.xlsx"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        ExcelImport.WriteTemplate(dialog.FileName, _entityName, _columns, await _categories());
        if (Messages.Confirm(this, "Şablon kaydedildi. Şimdi Excel'de açılsın mı?"))
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(dialog.FileName) { UseShellExecute = true });
    }

    private async Task ChooseFileAsync()
    {
        using var dialog = new OpenFileDialog { Filter = ExcelImport.FileFilter, Title = "İçe aktarılacak dosyayı seçin" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        _table = null;
        _preview = null;
        _grid.DataSource = null;
        _file.Text = Path.GetFileName(dialog.FileName);
        UpdateState();

        _table = ExcelImport.Read(dialog.FileName);
        _preview = await _import(_table, false);
        _grid.DataSource = _preview.Rows;
        UpdateState();
    }

    private async Task ApplyAsync()
    {
        if (_table is null || _preview is not { Applicable: > 0 }) return;
        if (_preview.Errors > 0 && !Messages.Confirm(this,
                $"{_preview.Errors} hatalı satır atlanacak; {_preview.Applicable} kayıt işlenecek. Devam edilsin mi?"))
            return;

        Result = await _import(_table, true);
        DialogResult = DialogResult.OK;
        Close();
    }

    private void UpdateState()
    {
        if (_preview is null)
        {
            _summary.Text = string.Empty;
            _apply.Text = "İçe Aktar";
            _apply.Enabled = false;
            return;
        }

        var parts = new List<string>();
        if (_preview.Added > 0) parts.Add($"<color={Hex(StatusColors.Green)}><b>{_preview.Added}</b> yeni</color>");
        if (_preview.Updated > 0) parts.Add($"<color={Hex(StatusColors.Blue)}><b>{_preview.Updated}</b> güncellenecek</color>");
        if (_preview.Unchanged > 0) parts.Add($"<b>{_preview.Unchanged}</b> değişiklik yok");
        if (_preview.Errors > 0) parts.Add($"<color={Hex(StatusColors.Red)}><b>{_preview.Errors}</b> hatalı (atlanacak)</color>");
        _summary.Text = string.Join("   ·   ", parts);
        _apply.Text = _preview.Applicable > 0 ? $"İçe Aktar ({_preview.Applicable} kayıt)" : "Aktarılacak kayıt yok";
        _apply.Enabled = _preview.Applicable > 0;
    }

    private async Task SafeAsync(Func<Task> action)
    {
        UseWaitCursor = true;
        try { await action(); }
        catch (Exception ex) { Messages.ShowError(this, ex); }
        finally { UseWaitCursor = false; }
    }

    private static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
}
