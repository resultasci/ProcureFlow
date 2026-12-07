using System.IO;
using System.Text.Json;
using DevExpress.LookAndFeel;

namespace ProcureFlow.WinUI.Infrastructure;

/// <summary>
/// Kullanıcının arayüz tercihleri (açık/koyu tema). %AppData%\ProcureFlow\ui.json dosyasında saklanır,
/// böylece bir sonraki açılışta aynı görünümle başlanır.
/// </summary>
public sealed class UiSettings
{
    private static readonly string FilePath =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ProcureFlow", "ui.json");

    public bool DarkMode { get; set; }

    public static UiSettings Current { get; private set; } = Load();

    private static UiSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<UiSettings>(File.ReadAllText(FilePath)) ?? new UiSettings();
        }
        catch
        {
            // Bozuk ayar dosyası uygulamayı durdurmamalı; varsayılanlarla devam edilir.
        }
        return new UiSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
        }
        catch
        {
            // Tercih kaydedilemezse yalnızca bir sonraki açılışta varsayılan tema gelir.
        }
    }

    /// <summary>Windows 11 (WXI) temasını seçili açık ya da koyu paletle uygular.</summary>
    public void ApplyTheme()
    {
        if (DarkMode)
            UserLookAndFeel.Default.SetSkinStyle(SkinSvgPalette.WXI.Darkness);
        else
            UserLookAndFeel.Default.SetSkinStyle(SkinStyle.WXI);
    }

    public void ToggleTheme()
    {
        DarkMode = !DarkMode;
        ApplyTheme();
        Save();
    }
}
