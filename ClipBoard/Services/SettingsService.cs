using System.IO;
using System.Text.Json;
using ClipBoard.Models;

namespace ClipBoard.Services;

public sealed class SettingsService
{
    private static readonly string SettingsPath = Path.Combine(AppPaths.RootDir, "settings.json");

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true
    };

    public AppSettings Load()
    {
        AppPaths.EnsureDirs();
        if (!File.Exists(SettingsPath))
            return new AppSettings();

        try
        {
            var json = File.ReadAllText(SettingsPath);
            return JsonSerializer.Deserialize<AppSettings>(json, JsonOpts) ?? new AppSettings();
        }
        catch
        {
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        AppPaths.EnsureDirs();
        var json = JsonSerializer.Serialize(settings, JsonOpts);
        File.WriteAllText(SettingsPath, json);
    }
}

public sealed class AppSettings
{
    public bool IsDarkMode { get; set; }
    public bool IsListening { get; set; } = true;
    public bool AutoCheckUpdate { get; set; } = true;
}
