using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using ClipBoard.Services;
using ClipBoard.ViewModels;
using FluentAvalonia.UI.Controls;
using FluentAvalonia.UI.Windowing;

namespace ClipBoard.Views;

public partial class MainWindow : AppWindow
{
    private const double SideBarMinWidth = 180;
    private const double SideBarMaxWidth = 360;
    private const double ContentMinWidth = 320;

    private static LocalizationService Loc => LocalizationService.Instance;
    private Grid? _mainGrid;
    private HotKeyService? _hotKey;

    public MainWindow()
    {
        InitializeComponent();
        _mainGrid = this.FindControl<Grid>("MainGrid");
        Loaded += OnLoaded;
        Closing += OnClosing;
    }

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            vm.DialogRequested += async (title, prompt, onConfirm) =>
                await ShowInputDialog(title, prompt, onConfirm);
            vm.ConfirmRequested += async (message, onConfirm) =>
                await ShowConfirmDialog(message, onConfirm);
            vm.HotKeyChanged += (vk, mods) => RegisterHotKey(vk, mods);
            vm.OpenHotKeyRecorderRequested += OnRecordHotKey;

            _hotKey = new HotKeyService(this);
            _hotKey.Triggered += () => App.ShowAndActivate(this);
            RegisterHotKey(vm.HotKeyVk, vm.HotKeyMods);
        }
    }

    private void RegisterHotKey(uint vk, uint mods)
    {
        if (_hotKey == null) return;
        _hotKey.Unregister();
        if (vk == 0) return;
        if (!_hotKey.TryRegister(vk, mods) && DataContext is MainWindowViewModel vm)
            vm.StatusText = Loc["error.hotkey_conflict"];
    }

    private void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        var app = (App)Application.Current!;
        if (vm.MinimizeToTray && !app.QuitRequested && e.CloseReason == WindowCloseReason.WindowClosing)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        _hotKey?.Dispose();
    }

    private void OnWorkspaceTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm && vm.IsSettingsView)
            vm.IsSettingsView = false;
    }

    private void OnSplitterDragDelta(object? sender, VectorEventArgs e)
    {
        var grid = _mainGrid!;
        var col1 = grid.ColumnDefinitions[0];
        var gridUsable = grid.Bounds.Width - grid.ColumnDefinitions[1].ActualWidth;
        var newWidth = col1.ActualWidth + e.Vector.X;

        if (newWidth < SideBarMinWidth) newWidth = SideBarMinWidth;
        if (newWidth > SideBarMaxWidth) newWidth = SideBarMaxWidth;
        if (gridUsable - newWidth < ContentMinWidth)
            newWidth = gridUsable - ContentMinWidth;

        col1.Width = new GridLength(newWidth, GridUnitType.Pixel);
        e.Handled = true;
    }

    private async void OnRecordHotKey()
    {
        var label = new TextBlock
        {
            Text = Loc["dialog.hotkey_prompt"],
            TextWrapping = TextWrapping.Wrap,
            MinWidth = 320
        };

        Key capturedKey = Key.None;
        KeyModifiers capturedMods = KeyModifiers.None;
        bool resolved = false;

        var dialog = new ContentDialog
        {
            Title = Loc["dialog.hotkey_title"],
            Content = label,
            CloseButtonText = Loc["dialog.cancel"]
        };

        EventHandler<KeyEventArgs>? handler = null;
        handler = (s, ev) =>
        {
            if (ev.Key == Key.Escape)
            {
                dialog.Hide();
                return;
            }
            if (HotKeyConverter.IsPureModifier(ev.Key)) return;

            uint vk = HotKeyConverter.ToVk(ev.Key);
            if (vk == 0)
            {
                label.Text = Loc.Format("dialog.hotkey_unsupported", ev.Key);
                return;
            }
            capturedKey = ev.Key;
            capturedMods = ev.KeyModifiers;
            resolved = true;
            ev.Handled = true;
            dialog.Hide();
        };
        AddHandler(KeyDownEvent, handler, RoutingStrategies.Tunnel);

        try { await dialog.ShowAsync(); }
        finally { RemoveHandler(KeyDownEvent, handler); }

        if (resolved && DataContext is MainWindowViewModel vm)
        {
            uint vk = HotKeyConverter.ToVk(capturedKey);
            uint mods = HotKeyConverter.ToMods(capturedMods);
            string display = HotKeyConverter.Format(capturedMods, capturedKey);
            vm.SetHotKey(vk, mods, display);
        }
    }

    private async Task ShowInputDialog(string title, string prompt, Action<string> onConfirm)
    {
        var input = new TextBox
        {
            Watermark = prompt,
            MinWidth = 320
        };

        var dialog = new ContentDialog
        {
            Title = title,
            Content = input,
            PrimaryButtonText = Loc["dialog.ok"],
            CloseButtonText = Loc["dialog.cancel"],
            DefaultButton = ContentDialogButton.Primary
        };

        input.AttachedToVisualTree += (_, _) => input.Focus();

        var result = await dialog.ShowAsync();
        if (result == ContentDialogResult.Primary && !string.IsNullOrWhiteSpace(input.Text))
            onConfirm(input.Text);
    }

    private async Task ShowConfirmDialog(string message, Action onConfirm)
    {
        var dialog = new ContentDialog
        {
            Title = Loc["dialog.confirm_title"],
            Content = new TextBlock
            {
                Text = message,
                TextWrapping = TextWrapping.Wrap,
                MinWidth = 320
            },
            PrimaryButtonText = Loc["dialog.ok"],
            CloseButtonText = Loc["dialog.cancel"],
            DefaultButton = ContentDialogButton.Close
        };

        var result = await dialog.ShowAsync();
        if (result == ContentDialogResult.Primary)
            onConfirm();
    }
}
