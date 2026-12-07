using System.IO;
using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using ProcureFlow.Business.Services;
using ProcureFlow.WinUI.Infrastructure;

namespace ProcureFlow.WinUI.Modules;

/// <summary>Veritabanının tam yedeğini alır ve önceki yedekleri listeler (yalnızca yönetici).</summary>
public class BackupModule : ModuleBase
{
    private readonly GridControl _grid;
    private readonly GridView _view;
    private readonly LabelControl _info = new();

    public BackupModule(IServiceProvider services) : base(services)
    {
        AddButton("Şimdi Yedekle", Icons.Save, BackupAsync, "Veritabanının o anki tam kopyasını .bak dosyası olarak alır.", primary: true);
        AddButton("Klasörü Aç", Icons.Open, () =>
        {
            Directory.CreateDirectory(BackupService.DefaultFolder);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(BackupService.DefaultFolder) { UseShellExecute = true });
            return Task.CompletedTask;
        }, showOverlay: false);
        AddButton("Yenile", Icons.Refresh, LoadDataAsync, shortcut: Keys.F5);

        _info.AllowHtmlString = true;
        _info.AutoSizeMode = LabelAutoSizeMode.Vertical;
        _info.Dock = DockStyle.Bottom;
        _info.Padding = new Padding(14, 10, 14, 12);
        _info.Appearance.ForeColor = StatusColors.Muted;
        _info.Text =
            $"Yedekler <b>{BackupService.DefaultFolder}</b> klasörüne kaydedilir. Düzenli olarak (örneğin haftada bir) yedek alıp " +
            "dosyaları başka bir diske veya buluta kopyalamanız önerilir.<br>" +
            "Geri yükleme tüm verinin üzerine yazdığı için bilinçli olarak programa konmamıştır; adımlar README'nin \"Yedekleme\" bölümündedir.";
        Controls.Add(_info);

        (_grid, _view) = GridSetup.CreateReadOnlyGrid(showFindPanel: false, emptyText: "Henüz yedek alınmamış. \"Şimdi Yedekle\" ile ilk yedeği alın.");
        var date = _view.Date(nameof(BackupFile.CreatedAt), "Tarih", 150);
        date.DisplayFormat.FormatString = "dd.MM.yyyy HH:mm:ss";
        _view.Text(nameof(BackupFile.Name), "Dosya", 360);
        _view.Text(nameof(BackupFile.SizeText), "Boyut", 100);
        Controls.Add(_grid);
        _grid.BringToFront();
    }

    public override string Caption => "Yedekleme";
    public override string Description => "Veritabanının tam yedeğini alın; olası bir arıza veya hatalı işlemde veriler kaybolmasın.";
    public override string IconKey => Icons.Save;

    public override Task LoadDataAsync()
    {
        _grid.DataSource = Get<BackupService>().List();
        return Task.CompletedTask;
    }

    private async Task BackupAsync()
    {
        var file = await Get<BackupService>().BackupAsync();
        await LoadDataAsync();
        Messages.Toast(FindForm(), $"Yedek alındı: {file.Name} ({file.SizeText})", "Yedekleme tamamlandı");
    }
}
