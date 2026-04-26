using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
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

    [ObservableProperty] private ObservableCollection<WorkspaceItemViewModel> _workspaces = [];
    [ObservableProperty] private WorkspaceItemViewModel? _selectedWorkspace;
    [ObservableProperty] private string _statusText = "就绪";
    [ObservableProperty] private bool _isListening = true;
    [ObservableProperty] private string _listeningIndicator = "● 监听中";
    [ObservableProperty] private bool _isDarkMode;
    [ObservableProperty] private ObservableCollection<ClipItemViewModel> _clips = [];
    [ObservableProperty] private bool _isDescending = true;
    [ObservableProperty] private string _sortIcon = "从新到旧";
    [ObservableProperty] private string _emptyHint = "选择一个工作区以查看记录";
    [ObservableProperty] private bool _hasClips;
    [ObservableProperty] private bool _isSettingsView;

    [ObservableProperty] private string _currentVersion = "0.0.0";
    [ObservableProperty] private string _latestVersion = "—";
    [ObservableProperty] private string _updateStatusText = "";
    [ObservableProperty] private bool _hasUpdate;
    [ObservableProperty] private bool _isCheckingUpdate;
    [ObservableProperty] private bool _autoCheckUpdate = true;
    private string? _latestReleaseUrl;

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

        _themeService.ApplyTheme(IsDarkMode);

        _updater = new UpdateCheckService();
        var ver = Assembly.GetExecutingAssembly().GetName().Version;
        CurrentVersion = ver != null ? $"{ver.Major}.{ver.Minor}.{ver.Build}" : "0.0.0";

        _watcher = new ClipboardWatcher(_db);
        _watcher.OnClipCaptured += OnClipCaptured;

        if (IsListening)
        {
            _watcher.Start();
            ListeningIndicator = "● 监听中";
        }
        else
        {
            ListeningIndicator = "○ 已暂停";
        }

        RefreshWorkspaces();
        UpdateStatus();

        if (AutoCheckUpdate)
            _ = CheckForUpdateAsync(silent: true);
    }

    partial void OnIsDarkModeChanged(bool value)
    {
        if (_themeService == null) return;
        _themeService.ApplyTheme(value);
        SaveSettings();
    }

    partial void OnIsListeningChanged(bool value)
    {
        ListeningIndicator = value ? "● 监听中" : "○ 已暂停";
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

    partial void OnAutoCheckUpdateChanged(bool value) => SaveSettings();

    [RelayCommand]
    private Task CheckForUpdate() => CheckForUpdateAsync(silent: false);

    private async Task CheckForUpdateAsync(bool silent)
    {
        if (IsCheckingUpdate) return;
        IsCheckingUpdate = true;
        UpdateStatusText ="正在检查更新…";
        try
        {
            var info = await _updater.CheckAsync(CurrentVersion);
            if (info == null)
            {
                if (!silent) UpdateStatusText ="未获取到发布信息";
                return;
            }

            LatestVersion = info.LatestVersion;
            _latestReleaseUrl = info.ReleaseUrl;
            HasUpdate = info.IsNewer;
            UpdateStatusText =info.IsNewer
                ? $"发现新版本：{info.LatestVersion}"
                : "已是最新版本";
        }
        catch (Exception ex)
        {
            UpdateStatusText =silent ? "" : $"检查失败：{ex.Message}";
        }
        finally
        {
            IsCheckingUpdate = false;
        }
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
        SortIcon = value ? "从新到旧" : "从旧到新";
        RefreshClips();
    }

    [RelayCommand]
    private void ToggleSortOrder() => IsDescending = !IsDescending;

    private void RefreshClips()
    {
        if (SelectedWorkspace == null)
        {
            Clips = [];
            EmptyHint = "选择一个工作区以查看记录";
            HasClips = false;
            return;
        }

        var clips = _db.ListClips(SelectedWorkspace.Id, 200);
        if (IsDescending)
            clips = clips.OrderByDescending(c => c.CreatedAt).ToList();
        else
            clips = clips.OrderBy(c => c.CreatedAt).ToList();

        Clips = new ObservableCollection<ClipItemViewModel>(
            clips.Select(c =>
            {
                var preview = c.Type == "text"
                    ? (c.Content ?? "").Replace("\n", " ").Replace("\r", "")
                    : $"[图片] {c.ImagePath}";
                if (preview.Length > 200) preview = preview[..200] + "...";

                var item = new ClipItemViewModel
                {
                    Id = c.Id,
                    Type = c.Type,
                    Content = c.Content,
                    ImagePath = c.ImagePath,
                    SizeBytes = c.SizeBytes,
                    CreatedAt = c.CreatedAt,
                    Preview = preview
                };
                item.OnDeleteRequested += OnDeleteClip;
                item.OnCopyRequested += OnCopyClip;
                return item;
            }));

        EmptyHint = Clips.Count == 0 ? "此工作区暂无记录" : "";
        HasClips = Clips.Count > 0;
    }

    private void OnDeleteClip(ClipItemViewModel item)
    {
        if (SelectedWorkspace == null) return;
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
                    StatusText = $"已复制文本（#{item.Id}）";
                }
                else if (item.Type == "image" && !string.IsNullOrEmpty(item.ImagePath))
                {
                    var ws = _db.GetActiveWorkspace();
                    if (ws == null) return;
                    var fullPath = Path.Combine(AppPaths.GetWorkspaceDir(ws.Name), item.ImagePath);
                    if (!File.Exists(fullPath)) return;

                    var data = await File.ReadAllBytesAsync(fullPath);
                    NativeClipboard.SetImage(data);
                    StatusText = $"已复制图片（#{item.Id}）";
                }
            }
            catch (Exception ex)
            {
                StatusText = $"复制失败：{ex.Message}";
            }
        });
    }

    private void SaveSettings()
    {
        _settingsService.Save(new AppSettings
        {
            IsDarkMode = IsDarkMode,
            IsListening = IsListening,
            AutoCheckUpdate = AutoCheckUpdate
        });
    }

    [RelayCommand]
    private void NewWorkspace()
    {
        ShowInputDialog("新建存储区", "存储区名称", name =>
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
        ShowInputDialog("重命名", $"重命名名称", newName =>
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
        ShowConfirmDialog($"确定删除存储区 '{name}'？\n所有条目和文件将被永久删除。", () =>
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
            StatusText = $"索引已导出到：{path}";
        }
        catch (Exception ex)
        {
            StatusText = $"导出失败：{ex.Message}";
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
            var last = clips.Count > 0 ? clips[0].CreatedAt : "无";
            var type = clips.Count > 0 ? clips[0].Type : "";
            StatusText = $"当前 active = {active.Name}  |  最后剪贴：{last} ({type})";
        }
        else
        {
            StatusText = "无 active 存储区";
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
        _watcher.Dispose();
    }
}
