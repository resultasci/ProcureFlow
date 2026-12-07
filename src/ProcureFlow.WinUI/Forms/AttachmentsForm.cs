using System.IO;
using DevExpress.XtraEditors;
using ProcureFlow.Business.Services;
using ProcureFlow.Entities.Documents;
using ProcureFlow.WinUI.Infrastructure;

namespace ProcureFlow.WinUI.Forms;

/// <summary>Bir belgenin ekleri: teklif PDF'i, fatura taraması, irsaliye, sözleşme… Ekle, aç, farklı kaydet, kaldır.</summary>
public sealed class AttachmentsForm : XtraForm
{
    private readonly AttachmentService _service;
    private readonly string _entityType;
    private readonly int _entityId;
    private readonly DevExpress.XtraGrid.GridControl _grid;
    private readonly DevExpress.XtraGrid.Views.Grid.GridView _view;
    private readonly SimpleButton _open, _saveAs, _delete;

    public AttachmentsForm(AttachmentService service, string entityType, int entityId, string title)
    {
        _service = service;
        _entityType = entityType;
        _entityId = entityId;

        Text = $"{title} · Ekler";
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        Size = new Size(960, 480);
        IconOptions.SvgImage = Icons.Get(Icons.Attach);

        (_grid, _view) = GridSetup.CreateReadOnlyGrid(showFindPanel: false,
            emptyText: "Henüz ek yok. \"Dosya Ekle\" ile teklif, fatura, irsaliye gibi belgeleri ekleyebilir ya da dosyaları buraya sürükleyebilirsiniz.");
        _view.Text(nameof(AttachmentInfo.FileName), "Dosya", 300);
        _view.Text(nameof(AttachmentInfo.SizeText), "Boyut", 80);
        _view.Text(nameof(AttachmentInfo.Note), "Not", 160);
        _view.Text(nameof(AttachmentInfo.UploadedBy), "Ekleyen", 140);
        var date = _view.Date(nameof(AttachmentInfo.UploadedAt), "Tarih", 140);
        date.DisplayFormat.FormatString = "dd.MM.yyyy HH:mm";
        _view.DoubleClick += async (_, _) => await SafeAsync(OpenAsync);
        _view.FocusedRowChanged += (_, _) => UpdateButtons();
        Controls.Add(_grid);

        var bar = new PanelControl { Dock = DockStyle.Top, Height = 48, BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder };
        var x = 10;
        SimpleButton Button(string text, string icon, Func<Task> action, int width)
        {
            var b = new SimpleButton { Text = text, Location = new Point(x, 9), Size = new Size(width, 30) };
            b.ImageOptions.SvgImage = Icons.Get(icon);
            b.ImageOptions.SvgImageSize = new Size(16, 16);
            b.Click += async (_, _) => await SafeAsync(action);
            bar.Controls.Add(b);
            x += width + 8;
            return b;
        }
        Button("Dosya Ekle", Icons.Attach, AddAsync, 140).Appearance.FontStyleDelta = FontStyle.Bold;
        _open = Button("Aç", Icons.Open, OpenAsync, 90);
        _saveAs = Button("Farklı Kaydet", Icons.Save, SaveAsAsync, 150);
        _delete = Button("Kaldır", Icons.Delete, DeleteAsync, 100);
        var limit = new LabelControl { Text = $"En fazla {DocumentAttachment.MaxSizeBytes / 1024 / 1024} MB · çalıştırılabilir dosyalar kabul edilmez", Location = new Point(x + 8, 17) };
        limit.Appearance.ForeColor = StatusColors.Muted;
        bar.Controls.Add(limit);
        Controls.Add(bar);

        // Dosyaları pencereye sürükleyip bırakarak da eklenebilir.
        AllowDrop = _grid.AllowDrop = true;
        DragEventHandler enter = (_, e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
        DragEventHandler drop = async (_, e) =>
        {
            if (e.Data?.GetData(DataFormats.FileDrop) is string[] files) await SafeAsync(() => AddFilesAsync(files));
        };
        DragEnter += enter; _grid.DragEnter += enter;
        DragDrop += drop; _grid.DragDrop += drop;

        Shown += async (_, _) => await SafeAsync(ReloadAsync);
    }

    private AttachmentInfo? Selected => _view.GetFocusedRow() as AttachmentInfo;

    private async Task ReloadAsync()
    {
        _grid.DataSource = await _service.GetAsync(_entityType, _entityId);
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        _open.Enabled = _saveAs.Enabled = Selected is not null;
        _delete.Enabled = Selected is { CanDelete: true };
    }

    private async Task AddAsync()
    {
        using var dialog = new OpenFileDialog { Multiselect = true, Title = "Eklenecek dosyaları seçin",
            Filter = "Tüm belgeler|*.pdf;*.png;*.jpg;*.jpeg;*.xlsx;*.xls;*.docx;*.doc;*.txt;*.csv;*.zip|Tüm dosyalar|*.*" };
        if (dialog.ShowDialog(this) == DialogResult.OK) await AddFilesAsync(dialog.FileNames);
    }

    private async Task AddFilesAsync(IEnumerable<string> paths)
    {
        var added = 0;
        foreach (var path in paths)
        {
            var info = new FileInfo(path);
            if (info.Length > DocumentAttachment.MaxSizeBytes)
                throw new ProcureFlow.Business.Common.BusinessRuleException($"'{info.Name}' çok büyük ({info.Length / 1024 / 1024} MB). En fazla {DocumentAttachment.MaxSizeBytes / 1024 / 1024} MB eklenebilir.");
            await _service.AddAsync(_entityType, _entityId, info.Name, await File.ReadAllBytesAsync(path));
            added++;
        }
        await ReloadAsync();
        if (added > 0) Messages.Toast(this, $"{added} dosya eklendi.");
    }

    private async Task OpenAsync()
    {
        if (Selected is not { } row) return;
        var (name, content) = await _service.GetContentAsync(row.Id);
        // Her açılış için ayrı klasör: aynı adlı dosyalar karışmaz.
        var folder = Path.Combine(Path.GetTempPath(), "ProcureFlow", "Ekler", Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, name);
        await File.WriteAllBytesAsync(path, content);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
    }

    private async Task SaveAsAsync()
    {
        if (Selected is not { } row) return;
        using var dialog = new SaveFileDialog { FileName = row.FileName, Filter = "Tüm dosyalar|*.*" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var (_, content) = await _service.GetContentAsync(row.Id);
        await File.WriteAllBytesAsync(dialog.FileName, content);
        Messages.Toast(this, "Dosya kaydedildi.");
    }

    private async Task DeleteAsync()
    {
        if (Selected is not { } row || !Messages.Confirm(this, $"'{row.FileName}' eki kaldırılsın mı?")) return;
        await _service.DeleteAsync(row.Id);
        await ReloadAsync();
    }

    private async Task SafeAsync(Func<Task> action)
    {
        UseWaitCursor = true;
        try { await action(); }
        catch (Exception ex) { Messages.ShowError(this, ex); }
        finally { UseWaitCursor = false; }
    }
}
