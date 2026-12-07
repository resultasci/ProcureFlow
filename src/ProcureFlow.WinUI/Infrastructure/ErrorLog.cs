namespace ProcureFlow.WinUI.Infrastructure;

/// <summary>Beklenmeyen hataları sorun giderme için %LOCALAPPDATA%\ProcureFlow\logs altına yazar.</summary>
public static class ErrorLog
{
    public static string LogDirectory { get; } = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ProcureFlow", "logs");

    public static void Write(Exception ex)
    {
        try
        {
            System.IO.Directory.CreateDirectory(LogDirectory);
            var file = System.IO.Path.Combine(LogDirectory, $"hata_{DateTime.Now:yyyyMMdd}.log");
            System.IO.File.AppendAllText(file, $"[{DateTime.Now:HH:mm:ss}] {ex}{Environment.NewLine}{Environment.NewLine}");
        }
        catch
        {
            // Günlük yazılamazsa uygulamanın çökmesine yol açmamalı.
        }
    }
}
