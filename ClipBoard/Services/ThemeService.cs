using System;
using Avalonia;
using Avalonia.Styling;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ClipBoard.Services;

public partial class ThemeService : ObservableObject
{
    [ObservableProperty] private bool _isDarkMode;

    public ThemeService()
    {
        IsDarkMode = Application.Current?.ActualThemeVariant == ThemeVariant.Dark;
    }

    public void ToggleTheme()
    {
        IsDarkMode = !IsDarkMode;
        if (Application.Current is null) return;
        Application.Current.RequestedThemeVariant = IsDarkMode ? ThemeVariant.Dark : ThemeVariant.Light;
    }

    public void ApplyTheme(bool dark)
    {
        IsDarkMode = dark;
        if (Application.Current is null) return;
        Application.Current.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
    }
}
