using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ClipBoard.Models;
using ClipBoard.Services;

namespace ClipBoard.ViewModels;

public partial class MainWindowViewModel : ViewModelBase
{
    private readonly DatabaseService _db;
    private readonly ExportService _exporter;
    private readonly ClipboardWatcher _watcher;
    private readonly SettingsService _settingsService;
    private readonly ThemeService _themeService;
    private readonly UpdateCheckService _updater;
    private readonly UpdateDownloader _downloader = new();
    private CancellationTokenSource? _downloadCts;
    private string? _latestDownloadUrl;

    private static LocalizationService Loc => LocalizationService.Instance;

    [ObservableProperty] private ObservableCollection<WorkspaceItemViewModel> _workspaces = [];
    [ObservableProperty] private WorkspaceItemViewModel? _selectedWorkspace;
    [ObservableProperty] private string _statusText = "";
    [ObservableProperty] private bool _isListening = true;
    [ObservableProperty] private string _listeningIndicator = "";
    [ObservableProperty] private bool _isDarkMode;
    [ObservableProperty] private ObservableCollection<ClipItemViewModel> _clips = [];
    [ObservableProperty] private bool _isDescending = true;
    [ObservableProperty] private string _sortIcon = "";
    [ObservableProperty] private string _emptyHint = "";
    [ObservableProperty] private bool _hasClips;
    [ObservableProperty] private bool _isSettingsView;

    [ObservableProperty] private string _currentVersion = "0.0.0";
    [ObservableProperty] private string _latestVersion = "—";
    [ObservableProperty] private string _updateStatusText = "";
    [ObservableProperty] private bool _hasUpdate;
    [ObservableProperty] private bool _isCheckingUpdate;
    [ObservableProperty] private bool _autoCheckUpdate = true;
    [ObservableProperty] private bool _isDownloading;
    [ObservableProperty] private bool _isPaused;
    [ObservableProperty] private bool _isDownloadComplete;
    [ObservableProperty] private double _downloadProgress;
    [ObservableProperty] private string _downloadSizeText = "";
    private string? _latestReleaseUrl;
    private string _lastUpdateStatusKey = "";
    private object[] _lastUpdateStatusArgs = [];

    [ObservableProperty] private bool _minimizeToTray = true;
    [ObservableProperty] private string _hotKeyDisplay = "";
    private uint _hotKeyVk;
    private uint _hotKeyMods;
    public uint HotKeyVk => _hotKeyVk;
    public uint HotKeyMods => _hotKeyMods;

    [ObservableProperty] private string _searchKeyword = "";
    [ObservableProperty] private DateTimeOffset? _filterStart;
    [ObservableProperty] private DateTimeOffset? _filterEnd;
    [ObservableProperty] private bool _showFilters;

    [ObservableProperty] private string _language = "zh-CN";
    [ObservableProperty] private List<LanguageOption> _languageOptions = [];
    [ObservableProperty] private LanguageOption? _selectedLanguage;

    public bool ShowDownloadButton => HasUpdate && !IsDownloading && !IsPaused && !IsDownloadComplete;
    public bool ShowPauseButton => IsDownloading;
    public bool ShowResumeButton => IsPaused && !IsDownloadComplete;
    public bool ShowInstallButton => IsDownloadComplete;
    public bool ShowProgressBar => IsDownloading || IsPaused || IsDownloadComplete;

    public bool ShowEmptyHint => !IsSettingsView && !HasClips;
    public bool ShowClipList  => !IsSettingsView && HasClips;
    public bool ShowClipToolbar => !IsSettingsView;

    private bool _isRefreshing;

    public MainWindowViewModel()
    {
        _db = new DatabaseService();
        _db.InitDb();
        _db.EnsureDefaultWorkspace();
        _exporter = new ExportService(_db);
        _settingsService = new SettingsService();
        _themeService = new ThemeService();

        var settings = _settingsService.Load();
        IsDarkMode = settings.IsDarkMode;
        IsListening = settings.IsListening;
        AutoCheckUpdate = settings.AutoCheckUpdate;
        MinimizeToTray = settings.MinimizeToTray;
        _hotKeyVk = settings.HotKeyVk;
        _hotKeyMods = settings.HotKeyMods;

        var lang = string.IsNullOrEmpty(settings.Language) ? "zh-CN" : settings.Language;
        Loc.SetLanguage(lang);
        Language = lang;
        RefreshLanguageOptions();
        StatusText = Loc["status.ready"];
        ListeningIndicator = Loc["status.listening"];
        SortIcon = Loc["sort.desc"];
        HotKeyDisplay = string.IsNullOrEmpty(settings.HotKeyDisplay) ? Loc["settings.hotkey.unset"] : settings.HotKeyDisplay;

        _themeService.ApplyTheme(IsDarkMode);

        _updater = new UpdateCheckService();
        var ver = Assembly.GetExecutingAssembly().GetName().Version;
        CurrentVersion = ver != null ? $"{ver.Major}.{ver.Minor}.{ver.Build}" : "0.0.0";

        UpdateDownloader.CleanupOldExe();

        _watcher = new ClipboardWatcher(_db);
        _watcher.OnClipCaptured += OnClipCaptured;

        if (IsListening)
        {
            _watcher.Start();
            ListeningIndicator = Loc["status.listening"];
        }
        else
        {
            ListeningIndicator = Loc["status.paused"];
        }

        RefreshWorkspaces();
        UpdateStatus();

        if (AutoCheckUpdate)
            _ = CheckForUpdateAsync(silent: true);
    }

    partial void OnLanguageChanged(string value)
    {
        if (string.IsNullOrEmpty(value)) return;
        Loc.SetLanguage(value);
        RefreshLocalizedDisplay();
        SaveSettings();
    }

    partial void OnSelectedLanguageChanged(LanguageOption? value)
    {
        if (value == null || value.Code == Language) return;
        Language = value.Code;
    }

    private void RefreshLanguageOptions()
    {
        var available = Loc.GetAvailableLanguages();
        LanguageOptions = available.Select(kvp => new LanguageOption { Code = kvp.Key, Display = kvp.Value }).ToList();
        SelectedLanguage = LanguageOptions.FirstOrDefault(o => o.Code == Language);
    }

    private void RefreshLocalizedDisplay()
    {
        StatusText = Loc["status.ready"];
        ListeningIndicator = IsListening ? Loc["status.listening"] : Loc["status.paused"];
        SortIcon = IsDescending ? Loc["sort.desc"] : Loc["sort.asc"];
        HotKeyDisplay = _hotKeyVk == 0 ? Loc["settings.hotkey.unset"] : HotKeyDisplay;
        if (!string.IsNullOrEmpty(_lastUpdateStatusKey))
            UpdateStatusText = _lastUpdateStatusArgs.Length > 0
                ? Loc.Format(_lastUpdateStatusKey, _lastUpdateStatusArgs)
                : Loc[_lastUpdateStatusKey];
        RefreshClips();
        UpdateStatus();
    }

    partial void OnIsDarkModeChanged(bool value)
    {
        if (_themeService == null) return;
        _themeService.ApplyTheme(value);
        SaveSettings();
    }

    partial void OnIsListeningChanged(bool value)
    {
        ListeningIndicator = value ? Loc["status.listening"] : Loc["status.paused"];
        if (_watcher == null) return;
        if (value)
            _watcher.Start();
        else
            _watcher.Stop();
        SaveSettings();
    }

    partial void OnSelectedWorkspaceChanged(WorkspaceItemViewModel? value)
    {
        if (_isRefreshing) return;
        if (value != null) IsSettingsView = false;
        RefreshClips();
    }

    partial void OnIsSettingsViewChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowEmptyHint));
        OnPropertyChanged(nameof(ShowClipList));
        OnPropertyChanged(nameof(ShowClipToolbar));
    }

    partial void OnHasClipsChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowEmptyHint));
        OnPropertyChanged(nameof(ShowClipList));
    }

    [RelayCommand]
    private void OpenSettings() => IsSettingsView = !IsSettingsView;

    partial void OnHasUpdateChanged(bool value) => RaiseDownloadVisibility();
    partial void OnIsDownloadingChanged(bool value) => RaiseDownloadVisibility();
    partial void OnIsPausedChanged(bool value) => RaiseDownloadVisibility();
    partial void OnIsDownloadCompleteChanged(bool value) => RaiseDownloadVisibility();

    private void RaiseDownloadVisibility()
    {
        OnPropertyChanged(nameof(ShowDownloadButton));
        OnPropertyChanged(nameof(ShowPauseButton));
        OnPropertyChanged(nameof(ShowResumeButton));
        OnPropertyChanged(nameof(ShowInstallButton));
        OnPropertyChanged(nameof(ShowProgressBar));
    }

    partial void OnAutoCheckUpdateChanged(bool value) => SaveSettings();

    private void SetUpdateStatus(string key, params object[] args)
    {
        _lastUpdateStatusKey = key;
        _lastUpdateStatusArgs = args;
        UpdateStatusText = string.IsNullOrEmpty(key) ? "" :
            args.Length > 0 ? Loc.Format(key, args) : Loc[key];
    }

    [RelayCommand]
    private Task CheckForUpdate() => CheckForUpdateAsync(silent: false);

    private async Task CheckForUpdateAsync(bool silent)
    {
        if (IsCheckingUpdate) return;
        IsCheckingUpdate = true;
        SetUpdateStatus("settings.update.checking");
        try
        {
            var info = await _updater.CheckAsync(CurrentVersion);
            if (info == null)
            {
                if (!silent) SetUpdateStatus("settings.update.no_info");
                return;
            }

            LatestVersion = info.LatestVersion;
            _latestReleaseUrl = info.ReleaseUrl;
            _latestDownloadUrl = info.DownloadUrl;
            HasUpdate = info.IsNewer;
            if (info.IsNewer)
                SetUpdateStatus("settings.update.new_version", info.LatestVersion);
            else
                SetUpdateStatus("settings.update.latest_version");

            ReconcilePending(info);
        }
        catch (Exception ex)
        {
            if (!silent) SetUpdateStatus("settings.update.check_error", ex.Message);
            else SetUpdateStatus("");
        }
        finally
        {
            IsCheckingUpdate = false;
        }
    }

    private void ReconcilePending(UpdateInfo info)
    {
        var pending = UpdateDownloader.LoadPending();
        if (pending == null) return;

        if (pending.Tag != info.LatestVersion ||
            !File.Exists(UpdateDownloader.PendingExePath))
        {
            UpdateDownloader.ClearPending();
            return;
        }

        var size = new FileInfo(UpdateDownloader.PendingExePath).Length;
        if (size >= pending.Total && pending.Total > 0)
        {
            IsDownloadComplete = true;
            IsPaused = false;
            DownloadProgress = 100;
            DownloadSizeText = $"{FormatSize(pending.Total)} / {FormatSize(pending.Total)}";
            SetUpdateStatus("settings.update.download_complete");
            PromptInstall();
        }
        else
        {
            IsPaused = true;
            DownloadProgress = pending.Total > 0 ? 100.0 * size / pending.Total : 0;
            DownloadSizeText = $"{FormatSize(size)} / {FormatSize(pending.Total)}";
            SetUpdateStatus("settings.update.download_paused");
        }
    }

    [RelayCommand]
    private Task DownloadUpdate() => StartDownloadAsync();

    [RelayCommand]
    private void PauseDownload()
    {
        try { _downloadCts?.Cancel(); } catch { }
    }

    [RelayCommand]
    private Task ResumeDownload() => StartDownloadAsync();

    private async Task StartDownloadAsync()
    {
        if (IsDownloading) return;
        if (string.IsNullOrEmpty(_latestDownloadUrl) || string.IsNullOrEmpty(LatestVersion) ||
            LatestVersion == "—")
        {
            SetUpdateStatus("settings.update.no_package");
            return;
        }

        _downloadCts?.Dispose();
        _downloadCts = new CancellationTokenSource();
        var ct = _downloadCts.Token;

        IsDownloading = true;
        IsPaused = false;
        IsDownloadComplete = false;
        SetUpdateStatus("settings.update.downloading");

        var progress = new Progress<DownloadProgress>(p =>
        {
            DownloadProgress = p.Total > 0 ? 100.0 * p.Downloaded / p.Total : 0;
            DownloadSizeText = $"{FormatSize(p.Downloaded)} / {FormatSize(p.Total)}";
        });

        try
        {
            await _downloader.DownloadAsync(LatestVersion, _latestDownloadUrl!, progress, ct);
            IsDownloading = false;
            IsDownloadComplete = true;
            DownloadProgress = 100;
            SetUpdateStatus("settings.update.downloaded");
            PromptInstall();
        }
        catch (OperationCanceledException)
        {
            IsDownloading = false;
            IsPaused = true;
            SetUpdateStatus("settings.update.cancelled");
        }
        catch (Exception ex)
        {
            IsDownloading = false;
            IsPaused = true;
            SetUpdateStatus("settings.update.download_error", ex.Message);
        }
    }

    [RelayCommand]
    private void InstallUpdate()
    {
        if (!IsDownloadComplete) return;
        ShowConfirmDialog(Loc["settings.update.install_prompt"], () =>
        {
            try
            {
                if (UpdateDownloader.LaunchInstaller())
                {
                    Cleanup();
                    Environment.Exit(0);
                }
                else
                {
                    SetUpdateStatus("settings.update.install_fail_not_found");
                }
            }
            catch (Exception ex)
            {
                SetUpdateStatus("settings.update.install_fail", ex.Message);
            }
        });
    }

    private void PromptInstall()
    {
        if (ConfirmRequested == null) return;
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            ShowConfirmDialog(Loc.Format("settings.update.install_prompt_new", LatestVersion), () =>
            {
                if (UpdateDownloader.LaunchInstaller())
                {
                    Cleanup();
                    Environment.Exit(0);
                }
            });
        });
    }

    private static string FormatSize(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
        if (bytes < 1024L * 1024 * 1024) return $"{bytes / (1024.0 * 1024):F1} MB";
        return $"{bytes / (1024.0 * 1024 * 1024):F2} GB";
    }

    [RelayCommand]
    private void OpenReleasePage()
    {
        if (string.IsNullOrEmpty(_latestReleaseUrl)) return;
        try
        {
            Process.Start(new ProcessStartInfo(_latestReleaseUrl) { UseShellExecute = true });
        }
        catch { }
    }

    partial void OnIsDescendingChanged(bool value)
    {
        SortIcon = value ? Loc["sort.desc"] : Loc["sort.asc"];
        RefreshClips();
    }

    [RelayCommand]
    private void ToggleSortOrder() => IsDescending = !IsDescending;

    private void RefreshClips()
    {
        if (SelectedWorkspace == null)
        {
            Clips = [];
            EmptyHint = Loc["status.no_workspace"];
            HasClips = false;
            return;
        }

        var keyword = string.IsNullOrWhiteSpace(SearchKeyword) ? null : SearchKeyword.Trim();
        var startStr = FilterStart?.LocalDateTime.ToString("yyyy-MM-ddT00:00:00");
        var endStr = FilterEnd?.LocalDateTime.ToString("yyyy-MM-ddT23:59:59");

        var clips = _db.ListClips(SelectedWorkspace.Id, 200, keyword, startStr, endStr);
        if (IsDescending)
            clips = clips.OrderByDescending(c => c.CreatedAt).ToList();
        else
            clips = clips.OrderBy(c => c.CreatedAt).ToList();

        var wsDir = AppPaths.GetWorkspaceDir(SelectedWorkspace.Name);
        Clips = new ObservableCollection<ClipItemViewModel>(
            clips.Select(c =>
            {
                var preview = c.Type == "text"
                    ? (c.Content ?? "").Replace("\n", " ").Replace("\r", "")
                    : "";
                if (preview.Length > 200) preview = preview[..200] + "...";

                var item = new ClipItemViewModel
                {
                    Id = c.Id,
                    Type = c.Type,
                    Content = c.Content,
                    ImagePath = c.ImagePath,
                    SizeBytes = c.SizeBytes,
                    CreatedAt = c.CreatedAt,
                    Preview = preview,
                    FullImagePath = !string.IsNullOrEmpty(c.ImagePath)
                        ? Path.Combine(wsDir, c.ImagePath) : null
                };
                item.OnDeleteRequested += OnDeleteClip;
                item.OnCopyRequested += OnCopyClip;
                item.RequestThumbnail();
                return item;
            }));

        if (Clips.Count == 0)
        {
            bool hasFilter = !string.IsNullOrEmpty(keyword) || FilterStart != null || FilterEnd != null;
            EmptyHint = hasFilter ? Loc["status.no_results"] : Loc["status.empty_workspace"];
        }
        else
        {
            EmptyHint = "";
        }
        HasClips = Clips.Count > 0;
    }

    private void OnDeleteClip(ClipItemViewModel item)
    {
        if (SelectedWorkspace == null) return;
        if (!string.IsNullOrEmpty(item.FullImagePath))
            ThumbnailCache.Invalidate(item.FullImagePath);
        _db.DeleteClip(SelectedWorkspace.Id, item.Id);
        RefreshClips();
        RefreshWorkspaces();
        UpdateStatus();
    }

    private void OnCopyClip(ClipItemViewModel item)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(async () =>
        {
            try
            {
                if (item.Type == "text" && !string.IsNullOrEmpty(item.Content))
                {
                    var tl = Avalonia.Controls.TopLevel.GetTopLevel(
                        Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop
                            ? desktop.MainWindow : null);
                    if (tl?.Clipboard != null)
                        await tl.Clipboard.SetTextAsync(item.Content);
                    StatusText = Loc.Format("status.copy_text", item.Id);
                }
                else if (item.Type == "image" && !string.IsNullOrEmpty(item.ImagePath))
                {
                    var ws = _db.GetActiveWorkspace();
                    if (ws == null) return;
                    var fullPath = Path.Combine(AppPaths.GetWorkspaceDir(ws.Name), item.ImagePath);
                    if (!File.Exists(fullPath)) return;

                    var data = await File.ReadAllBytesAsync(fullPath);
                    NativeClipboard.SetImage(data);
                    StatusText = Loc.Format("status.copy_image", item.Id);
                }
            }
            catch (Exception ex)
            {
                StatusText = Loc.Format("status.copy_error", ex.Message);
            }
        });
    }

    private void SaveSettings()
    {
        _settingsService.Save(new AppSettings
        {
            IsDarkMode = IsDarkMode,
            IsListening = IsListening,
            AutoCheckUpdate = AutoCheckUpdate,
            MinimizeToTray = MinimizeToTray,
            HotKeyVk = _hotKeyVk,
            HotKeyMods = _hotKeyMods,
            HotKeyDisplay = _hotKeyVk == 0 ? "" : HotKeyDisplay,
            Language = Language
        });
    }

    public event Action<uint, uint>? HotKeyChanged;
    public event Action? OpenHotKeyRecorderRequested;

    [RelayCommand]
    private void RecordHotKey() => OpenHotKeyRecorderRequested?.Invoke();

    public void SetHotKey(uint vk, uint mods, string display)
    {
        _hotKeyVk = vk;
        _hotKeyMods = mods;
        HotKeyDisplay = vk == 0 ? Loc["settings.hotkey.unset"] : display;
        SaveSettings();
        HotKeyChanged?.Invoke(vk, mods);
    }

    [RelayCommand]
    private void ClearHotKey() => SetHotKey(0, 0, "");

    partial void OnMinimizeToTrayChanged(bool value) => SaveSettings();
    partial void OnSearchKeywordChanged(string value) => RefreshClips();
    partial void OnFilterStartChanged(DateTimeOffset? value) => RefreshClips();
    partial void OnFilterEndChanged(DateTimeOffset? value) => RefreshClips();

    [RelayCommand]
    private void ToggleFilters() => ShowFilters = !ShowFilters;

    [RelayCommand]
    private void ClearFilters()
    {
        SearchKeyword = "";
        FilterStart = null;
        FilterEnd = null;
    }

    [RelayCommand]
    private void NewWorkspace()
    {
        ShowInputDialog(
            Loc["dialog.new_workspace_title"],
            Loc["dialog.new_workspace_prompt"],
            name =>
        {
            if (string.IsNullOrWhiteSpace(name)) return;
            name = name.Trim();
            if (_db.GetWorkspaceByName(name) != null) return;
            _db.CreateWorkspace(name);
            RefreshWorkspaces();
        });
    }

    [RelayCommand]
    private void ActivateWorkspace()
    {
        if (SelectedWorkspace == null) return;
        _db.ActivateWorkspace(SelectedWorkspace.Name);
        RefreshWorkspaces();
        UpdateStatus();
    }

    [RelayCommand]
    private void RenameWorkspace()
    {
        if (SelectedWorkspace == null) return;
        var oldName = SelectedWorkspace.Name;
        ShowInputDialog(
            Loc["dialog.rename_title"],
            Loc["dialog.rename_prompt"],
            newName =>
        {
            if (string.IsNullOrWhiteSpace(newName)) return;
            _db.RenameWorkspace(oldName, newName.Trim());
            RefreshWorkspaces();
            UpdateStatus();
        });
    }

    [RelayCommand]
    private void DeleteWorkspace()
    {
        if (SelectedWorkspace == null) return;
        var name = SelectedWorkspace.Name;
        ShowConfirmDialog(
            Loc.Format("dialog.delete_confirm", name),
            () =>
        {
            _db.DeleteWorkspace(name);
            RefreshWorkspaces();
            UpdateStatus();
        });
    }

    [RelayCommand]
    private void OpenDirectory()
    {
        if (SelectedWorkspace == null) return;
        var dir = AppPaths.GetWorkspaceDir(SelectedWorkspace.Name);
        Directory.CreateDirectory(dir);
        Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true });
    }

    [RelayCommand]
    private void ExportIndex()
    {
        if (SelectedWorkspace == null) return;
        try
        {
            var path = _exporter.ExportIndex(SelectedWorkspace.Name);
            StatusText = Loc.Format("status.export_success", path);
        }
        catch (Exception ex)
        {
            StatusText = Loc.Format("status.export_error", ex.Message);
        }
    }

    private void OnClipCaptured(string type)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (IsSettingsView) IsSettingsView = false;
            RefreshWorkspaces();
            RefreshClips();
            UpdateStatus();
        });
    }

    private void RefreshWorkspaces()
    {
        var list = _db.ListWorkspaces();
        var selectedId = SelectedWorkspace?.Id;

        _isRefreshing = true;
        try
        {
            Workspaces = new ObservableCollection<WorkspaceItemViewModel>(
                list.Select(ws => new WorkspaceItemViewModel
                {
                    Id = ws.Id,
                    Name = ws.Name,
                    IsActive = ws.IsActive,
                    ClipCount = ws.ClipCount,
                    CreatedAt = ws.CreatedAt
                }));

            SelectedWorkspace = selectedId.HasValue
                ? Workspaces.FirstOrDefault(w => w.Id == selectedId.Value)
                : null;
        }
        finally
        {
            _isRefreshing = false;
        }

        RefreshClips();
    }

    private void UpdateStatus()
    {
        var active = _db.GetActiveWorkspace();
        if (active != null)
        {
            var clips = _db.ListClips(active.Id, 1);
            var last = clips.Count > 0 ? clips[0].CreatedAt : Loc["status.last_clip_none"];
            var type = clips.Count > 0 ? clips[0].Type : "";
            StatusText = Loc.Format("status.bar_format", active.Name, last, type);
        }
        else
        {
            StatusText = Loc["status.no_active_workspace"];
        }
    }

    public event Func<string, string, Action<string>, Task>? DialogRequested;
    public event Func<string, Action, Task>? ConfirmRequested;

    private void ShowInputDialog(string title, string prompt, Action<string> onConfirm)
    {
        DialogRequested?.Invoke(title, prompt, onConfirm);
    }

    private void ShowConfirmDialog(string message, Action onConfirm)
    {
        ConfirmRequested?.Invoke(message, onConfirm);
    }

    public void Cleanup()
    {
        SaveSettings();
        try { _downloadCts?.Cancel(); } catch { }
        _watcher.Dispose();
    }
}
