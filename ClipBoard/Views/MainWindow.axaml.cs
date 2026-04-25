using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Input;
using Avalonia.Layout;
using ClipBoard.ViewModels;

namespace ClipBoard.Views;

public partial class MainWindow : Window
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
        ExtendClientAreaTitleBarHeightHint = -1;
    }

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        var titleBar = this.FindControl<Border>("TitleBarBorder");
        if (titleBar != null)
        {
            titleBar.PointerPressed += (s, ev) =>
            {
                if (ev.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
                    BeginMoveDrag(ev);
            };
        }

        if (DataContext is MainWindowViewModel vm)
        {
            vm.DialogRequested += async (title, prompt, onConfirm) =>
            {
                await ShowInputDialog(title, prompt, onConfirm);
            };
            vm.ConfirmRequested += async (message, onConfirm) =>
            {
                await ShowConfirmDialog(message, onConfirm);
            };
        }
    }

    private void OnSplitterDragDelta(object? sender, Avalonia.Input.VectorEventArgs e)
    {
        var grid = _mainGrid!;
        var col1 = grid.ColumnDefinitions[0];
        var gridUsable = grid.Bounds.Width - grid.ColumnDefinitions[1].ActualWidth;
        var newWidth = col1.ActualWidth + e.Vector.X;

        if (newWidth < SideBarMinWidth)
            newWidth = SideBarMinWidth;
        if (newWidth > SideBarMaxWidth)
            newWidth = SideBarMaxWidth;
        if (gridUsable - newWidth < ContentMinWidth)
            newWidth = gridUsable - ContentMinWidth;

        col1.Width = new GridLength(newWidth, GridUnitType.Pixel);
        e.Handled = true;
    }

    private async Task ShowInputDialog(string title, string prompt, Action<string> onConfirm)
    {
        var dialog = new Window
        {
            Title = title,
            Width = 360,
            Height = 180,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false
        };

        var input = new TextBox
        {
            Watermark = prompt,
            Margin = new Avalonia.Thickness(0, 8),
            CornerRadius = new Avalonia.CornerRadius(6),
        };

        var okBtn = new Button
        {
            Content = "确定",
            Classes = { "accent-btn" },
            HorizontalAlignment = HorizontalAlignment.Right,
            IsDefault = true
        };

        var cancelBtn = new Button
        {
            Content = "取消",
            Classes = { "modern-btn" },
            HorizontalAlignment = HorizontalAlignment.Right,
            IsCancel = true
        };

        okBtn.Click += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(input.Text))
            {
                onConfirm(input.Text);
                dialog.Close();
            }
        };

        cancelBtn.Click += (_, _) => dialog.Close();

        var panel = new StackPanel
        {
            Margin = new Avalonia.Thickness(20),
            Children =
            {
                new TextBlock { Text = prompt, FontSize = 14 },
                input,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8,
                    Margin = new Avalonia.Thickness(0, 12, 0, 0),
                    Children = { cancelBtn, okBtn }
                }
            }
        };

        dialog.Content = panel;
        await dialog.ShowDialog(this);
    }

    private async Task ShowConfirmDialog(string message, Action onConfirm)
    {
        var dialog = new Window
        {
            Title = "确认",
            Width = 400,
            Height = 200,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false
        };

        var yesBtn = new Button
        {
            Content = "确定",
            Classes = { "accent-btn" },
            IsDefault = true
        };

        var noBtn = new Button
        {
            Content = "取消",
            Classes = { "modern-btn" },
            IsCancel = true
        };

        yesBtn.Click += (_, _) =>
        {
            onConfirm();
            dialog.Close();
        };

        noBtn.Click += (_, _) => dialog.Close();

        var panel = new StackPanel
        {
            Margin = new Avalonia.Thickness(20),
            Children =
            {
                new TextBlock
                {
                    Text = message, FontSize = 14,
                    TextWrapping = Avalonia.Media.TextWrapping.Wrap
                },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8,
                    Margin = new Avalonia.Thickness(0, 20, 0, 0),
                    Children = { noBtn, yesBtn }
                }
            }
        };

        dialog.Content = panel;
        await dialog.ShowDialog(this);
    }

    private void OnMinimizeClick(object? sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
            vm.Cleanup();
        Close();
    }
}
