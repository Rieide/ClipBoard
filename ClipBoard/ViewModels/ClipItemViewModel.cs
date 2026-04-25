using System;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClipBoard.ViewModels;

public partial class ClipItemViewModel : ObservableObject
{
    [ObservableProperty] private int _id;
    [ObservableProperty] private string _type = "";
    [ObservableProperty] private string? _content;
    [ObservableProperty] private string? _imagePath;
    [ObservableProperty] private long _sizeBytes;
    [ObservableProperty] private string _createdAt = "";
    [ObservableProperty] private string _preview = "";

    public event Action<ClipItemViewModel>? OnDeleteRequested;
    public event Action<ClipItemViewModel>? OnCopyRequested;

    [RelayCommand]
    private void Delete() => OnDeleteRequested?.Invoke(this);

    [RelayCommand]
    private void Copy() => OnCopyRequested?.Invoke(this);
}
