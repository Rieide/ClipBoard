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
    public bool MinimizeToTray { get; set; } = true;

    /// <summary>Win32 virtual-key code; 0 = unset.</summary>
    public uint HotKeyVk { get; set; }

    /// <summary>Win32 hotkey modifier flags (MOD_ALT=1, MOD_CONTROL=2, MOD_SHIFT=4, MOD_WIN=8).</summary>
    public uint HotKeyMods { get; set; }

    /// <summary>Human-readable display string (e.g. "Ctrl+Alt+V"); empty when unset.</summary>
    public string HotKeyDisplay { get; set; } = "";

    /// <summary>UI language code (e.g. "zh-CN", "en-US").</summary>
    public string Language { get; set; } = "zh-CN";
}
