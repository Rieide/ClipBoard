using System;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using ClipBoard.Services;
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
    [ObservableProperty] private Bitmap? _thumbnail;

    public bool IsImage => Type == "image";
    public bool IsText => Type != "image";

    public string? FullImagePath { get; set; }

    partial void OnTypeChanged(string value)
    {
        OnPropertyChanged(nameof(IsImage));
        OnPropertyChanged(nameof(IsText));
    }

    public void RequestThumbnail()
    {
        if (!IsImage || string.IsNullOrEmpty(FullImagePath) || Thumbnail != null) return;
        var path = FullImagePath;
        _ = LoadAsync(path);

        async System.Threading.Tasks.Task LoadAsync(string p)
        {
            var bmp = await ThumbnailCache.GetAsync(p);
            if (bmp == null) return;
            await Dispatcher.UIThread.InvokeAsync(() => Thumbnail = bmp);
        }
    }

    public event Action<ClipItemViewModel>? OnDeleteRequested;
    public event Action<ClipItemViewModel>? OnCopyRequested;

    [RelayCommand]
    private void Delete() => OnDeleteRequested?.Invoke(this);

    [RelayCommand]
    private void Copy() => OnCopyRequested?.Invoke(this);
}
