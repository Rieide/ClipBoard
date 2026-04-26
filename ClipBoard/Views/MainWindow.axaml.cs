using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using ClipBoard.ViewModels;
using FluentAvalonia.UI.Controls;
using FluentAvalonia.UI.Windowing;

namespace ClipBoard.Views;

public partial class MainWindow : AppWindow
{
    private const double SideBarMinWidth = 180;
    private const double SideBarMaxWidth = 360;
    private const double ContentMinWidth = 320;

    private Grid? _mainGrid;

    public MainWindow()
    {
        InitializeComponent();
        _mainGrid = this.FindControl<Grid>("MainGrid");
        Loaded += OnLoaded;
    }

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            vm.DialogRequested += async (title, prompt, onConfirm) =>
                await ShowInputDialog(title, prompt, onConfirm);
            vm.ConfirmRequested += async (message, onConfirm) =>
                await ShowConfirmDialog(message, onConfirm);
        }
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
            PrimaryButtonText = "确定",
            CloseButtonText = "取消",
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
            Title = "确认",
            Content = new TextBlock
            {
                Text = message,
                TextWrapping = TextWrapping.Wrap,
                MinWidth = 320
            },
            PrimaryButtonText = "确定",
            CloseButtonText = "取消",
            DefaultButton = ContentDialogButton.Close
        };

        var result = await dialog.ShowAsync();
        if (result == ContentDialogResult.Primary)
            onConfirm();
    }
}
