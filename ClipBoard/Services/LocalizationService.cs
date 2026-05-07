using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Text.Json;
using ClipBoard.Models;

namespace ClipBoard.Services;

public sealed class LocalizationService : INotifyPropertyChanged
{
    public static readonly LocalizationService Instance = new();

    private Dictionary<string, string> _strings = [];
    private string _currentLanguage = "";

    public string CurrentLanguage => _currentLanguage;

    public string this[string key]
    {
        get
        {
            if (_strings.TryGetValue(key, out var value))
                return value;
            return key;
        }
    }

    public string Format(string key, params object[] args)
    {
        var template = this[key];
        return template == key ? key : string.Format(template, args);
    }

    public void SetLanguage(string lang)
    {
        if (_currentLanguage == lang) return;
        _currentLanguage = lang;
        LoadLanguage(lang);
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    }

    private void LoadLanguage(string lang)
    {
        var path = Path.Combine(AppPaths.LocalizationDir, $"{lang}.json");
        if (!File.Exists(path))
        {
            _strings = [];
            return;
        }

        try
        {
            var json = File.ReadAllText(path);
            _strings = JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? [];
        }
        catch
        {
            _strings = [];
        }
    }

    public IReadOnlyDictionary<string, string> GetAvailableLanguages()
    {
        var result = new Dictionary<string, string>();
        AppPaths.EnsureDirs();
        if (!Directory.Exists(AppPaths.LocalizationDir)) return result;

        foreach (var f in Directory.GetFiles(AppPaths.LocalizationDir, "*.json"))
        {
            var lang = Path.GetFileNameWithoutExtension(f);
            var displayKey = $"lang.{lang}";
            var display = this[displayKey] != displayKey ? this[displayKey] : lang;
            result[lang] = display;
        }

        return result;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}
