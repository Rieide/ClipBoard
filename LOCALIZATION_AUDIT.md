# Localization Implementation — Audit Summary

## Overview

Introduced a JSON-keyed localization system inspired by Clausewitz engine's approach, but using JSON (leveraging existing `System.Text.Json` dependency) instead of custom text format. Supports **8 languages** with runtime switching via a settings dropdown — zero code changes needed to add more.

## Architecture

```
localization/
├── zh-CN.json              # 中文 (Chinese)
├── en-US.json              # English
├── ja-JP.json              # 日本語 (Japanese)
├── de-DE.json              # Deutsch (German)
├── it-IT.json              # Italiano (Italian)
├── fr-FR.json              # Français (French)
├── es-ES.json              # Español (Spanish)
└── ru-RU.json              # Русский (Russian)

Services/
├── LocalizationService.cs   # Singleton: loads JSON → Dictionary<string,string>, INotifyPropertyChanged
└── LocExtension.cs          # MarkupExtension: XAML {loc:Loc Key=xxx} → direct SetValue + PropertyChanged subscription

Models/
└── LanguageOption.cs        # Simple DTO: Code + Display for ComboBox binding
```

### Data Flow

1. **Startup**: `MainWindowViewModel` constructor calls `Loc.SetLanguage(lang)` → `LocalizationService.LoadLanguage()` reads `localization/<lang>.json` → `JsonSerializer.Deserialize<Dictionary<string,string>>()` → stores in `_strings`
2. **XAML**: `{loc:Loc Key=workspace.title}` → `LocExtension.ProvideValue()`:
   - Reads `LocalizationService.Instance[Key]` as initial value → calls `ao.SetValue(prop, value)` directly
   - Subscribes to `LocalizationService.Instance.PropertyChanged` via weak-reference handler → pushes updated values on language switch
3. **C# code**: Uses `Loc["key"]` (indexer) and `Loc.Format("key", args...)` (string.Format wrapper)
   - `SetUpdateStatus(key, args...)` helper tracks last key+args for re-translation on language switch
4. **Language switch**: ComboBox `SelectedItem` change → `OnSelectedLanguageChanged()` → `OnLanguageChanged()`:
   - `Loc.SetLanguage(newLang)` → reloads JSON → raises `PropertyChanged(null)`
   - All XAML `LocExtension` subscribers fire → `SetValue` pushes new translations to UI
   - `RefreshLocalizedDisplay()` re-computes all ViewModel ObservableProperty strings **including** the last `UpdateStatusText`

### Scalability

- **Add a language**: create `localization/<code>.json` with all 100 keys → auto-detected by `GetAvailableLanguages()`
- **Add UI strings**: add key to all JSON files → use `{loc:Loc Key=new.key}` in XAML or `Loc["new.key"]` in C#

## Files Changed

### New Files (9)

| File | Lines | Purpose |
|------|-------|---------|
| `localization/zh-CN.json` | 114 | Chinese translation table (100 keys) |
| `localization/en-US.json` | 114 | English translation table |
| `localization/ja-JP.json` | 114 | Japanese translation table |
| `localization/de-DE.json` | 114 | German translation table |
| `localization/it-IT.json` | 114 | Italian translation table |
| `localization/fr-FR.json` | 114 | French translation table |
| `localization/es-ES.json` | 114 | Spanish translation table |
| `localization/ru-RU.json` | 114 | Russian translation table |
| `Services/LocalizationService.cs` | 79 | Singleton, JSON loader, `string` indexer, `Format()`, `GetAvailableLanguages()`, `INotifyPropertyChanged` |
| `Services/LocExtension.cs` | 48 | XAML markup extension: direct `SetValue` + weak-reference `PropertyChanged` subscription |
| `Models/LanguageOption.cs` | 8 | ComboBox ItemSource DTO (`Code` + `Display`) |

### Modified Files (8)

| File | Change Summary |
|------|---------------|
| `Models/AppPaths.cs` | Added `LocalizationDir` (at `AppContext.BaseDirectory/localization`) + `Directory.CreateDirectory` |
| `Services/SettingsService.cs` | Added `Language` field to `AppSettings` |
| `Services/NativeClipboard.cs` | Hardcoded `"无法打开剪贴板"` → `Loc["error.clipboard_open"]` |
| `ViewModels/MainWindowViewModel.cs` | All ~45 hardcoded strings → `Loc[]`/`Loc.Format()`; added `Language`/`LanguageOptions`/`SelectedLanguage`; `RefreshLocalizedDisplay()` for code-set strings; `SetUpdateStatus()` key-tracking helper |
| `Views/MainWindow.axaml` | All ~40 XAML hardcoded Chinese → `{loc:Loc Key=xxx}`; added Language ComboBox settings card |
| `Views/MainWindow.axaml.cs` | Dialog strings (`"确定"`/`"取消"`/etc.) → `Loc["dialog.*"]` |
| `App.axaml.cs` | Tray menu headers programmatically set via `Loc[]`; subscribes to language change |
| `ClipBoard.csproj` | Added `<None Update="localization\*.json">` with `CopyToOutputDirectory` |

## Translation Key Catalog (100 keys)

### Static strings (no parameters)
`app.title`, `workspace.*` (7), `clip.*` (2), `sort.*` (3), `search.placeholder`, `filter.*` (6),
`status.ready`, `status.listening`, `status.paused`, `status.no_workspace`, `status.no_results`,
`status.empty_workspace`, `status.no_active_workspace`, `status.last_clip_none`,
`settings.*` (21: title, return, language, listening*, dark_mode*, tray*, hotkey*, update*),
`dialog.*` (8: confirm_title, ok, cancel, plus 5 data-driven), `tray.*` (3), `error.*` (2),
`lang.*` (8)

### Format strings (use `string.Format` positional `{0}`, `{1}`, ...)
`status.copy_text` (`{0}`=clip id), `status.copy_image` (`{0}`=clip id),
`status.copy_error` (`{0}`=exception message), `status.export_success` (`{0}`=path),
`status.export_error` (`{0}`=exception message), `status.bar_format` (`{0}`=name, `{1}`=time, `{2}`=type),
`settings.update.new_version` (`{0}`=version), `settings.update.check_error` (`{0}`=message),
`settings.update.download_error` (`{0}`=message), `settings.update.install_fail` (`{0}`=message),
`settings.update.install_prompt_new` (`{0}`=version),
`dialog.delete_confirm` (`{0}`=workspace name), `dialog.hotkey_unsupported` (`{0}`=key)

## Bug Fixes Applied

### Fix 1: Initial load skipped (`LocalizationService.cs:8`)

**Symptom**: First launch displayed raw keys like `settings.update.cancelled` instead of translated text.

**Root Cause**: `_currentLanguage` initialized to `"zh-CN"`, same as `AppSettings.Language` default. `SetLanguage()` has guard `if (_currentLanguage == lang) return;`, which short-circuited the initial `LoadLanguage()` call. `_strings` remained empty, indexer fell back to returning the key as-is.

**Fix**: Changed `_currentLanguage` initial value from `"zh-CN"` to `""` — ensures the first `SetLanguage()` always executes `LoadLanguage()`.

### Fix 2: XAML strings not updating on language switch (`LocExtension.cs`)

**Symptom**: Switching to English only updated status bar and "未设置" (ViewModel-driven strings); XAML `{loc:Loc}` elements kept Chinese.

**Root Cause**: Original `LocExtension.ProvideValue()` returned a `Avalonia.Data.Binding` with `Source=LocalizationService.Instance, Path=[key]`. With `AvaloniaUseCompiledBindingsByDefault=true` and `x:DataType="vm:MainWindowViewModel"`, Avalonia's compiler tried to compile this Binding against `MainWindowViewModel` — mismatched Source caused silent failure.

**Fix**: Replaced Binding with direct `SetValue` + weak-reference `PropertyChanged` subscription (see Design Decision #3).

### Fix 3: `UpdateStatusText` stale after language switch (`MainWindowViewModel.cs`)

**Symptom**: "已是最新版本" always displayed in Japanese (the language active when the update check ran), never changed when switching languages.

**Root Cause**: `UpdateStatusText` was set imperatively at check/download/install time using the current language's `Loc[]`. `RefreshLocalizedDisplay()` did not include `UpdateStatusText` in its re-translation loop.

**Fix**: Introduced `_lastUpdateStatusKey` / `_lastUpdateStatusArgs` tracking fields and `SetUpdateStatus(key, args...)` helper. All 13 call sites changed from `UpdateStatusText = Loc["..."]` to `SetUpdateStatus("...")`. `RefreshLocalizedDisplay()` re-applies the stored key with the new language dictionary.

## Design Decisions

1. **JSON over custom .txt**: Uses existing `System.Text.Json` (zero new dependencies), handles special characters (quotes, colons) correctly
2. **`PropertyChanged(null)`**: Raises with `null` property name as bulk-invalidate signal — triggers all XAML subscribers and `RefreshLocalizedDisplay()` in one call
3. **Direct `SetValue` over `Binding`**: Avalonia compiled bindings cannot resolve `Binding` objects returned by markup extensions when the Source type differs from `x:DataType`. `SetValue` + event subscription bypasses the binding system entirely
4. **WeakReference cleanup**: Prevents `LocExtension` subscribers from keeping UI elements alive after unmount. Handler self-unsubscribes when WeakReference is collected
5. **LanguageOption DTO instead of KeyValuePair**: Avalonia ComboBox lacks `DisplayMemberPath`/`SelectedValuePath`; using `SelectedItem` + `ItemTemplate` with a DTO works reliably
6. **`Format()` wraps `string.Format`**: JSON uses positional `{0}`/`{1}` placeholders (named `{name}` not supported by `string.Format`)
7. **`RefreshLocalizedDisplay()`**: Explicitly re-computes all code-set ObservableProperty strings (StatusText, ListeningIndicator, SortIcon, HotKeyDisplay, UpdateStatusText, etc.) on language change
8. **`SetUpdateStatus()` key tracking**: Stores the localization key + format args of the last `UpdateStatusText`. Re-applied in `RefreshLocalizedDisplay()` so update status text follows language switches
9. **Tray menu via code-behind**: `NativeMenu` items don't support XAML data binding; headers set programmatically in `App.axaml.cs`, updated via `LocalizationService.PropertyChanged` subscription

## Verification

- **Build**: `dotnet build` succeeds with 0 errors (3 pre-existing warnings unrelated to localization)
- **JSON validity**: All 8 JSON files pass `json.load()` validation, each with exactly 100 keys
- **Output**: All `localization/*.json` files confirmed at `bin/Debug/net10.0/localization/`
- **Languages**: zh-CN, en-US, ja-JP, de-DE, it-IT, fr-FR, es-ES, ru-RU

## Known Limitations

1. **No hot-reload of JSON files**: Language change triggers full dictionary reload — modifying a JSON at runtime requires re-selecting the language in the dropdown
2. **CLI/error strings not exhaustively localized**: Only UI-visible strings are covered; exception messages from service classes may still be in Chinese
3. **Fallback to key name**: If a `.json` file is missing or a key is absent from the dictionary, the raw key string is displayed (graceful degradation over crashing)
4. **Manual translation quality**: Non-Chinese/English translations are machine-generated and may contain inaccuracies
