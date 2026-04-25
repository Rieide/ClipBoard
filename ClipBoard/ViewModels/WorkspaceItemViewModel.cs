using CommunityToolkit.Mvvm.ComponentModel;

namespace ClipBoard.ViewModels;

public partial class WorkspaceItemViewModel : ObservableObject
{
    [ObservableProperty] private int _id;
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private bool _isActive;
    [ObservableProperty] private int _clipCount;
    [ObservableProperty] private string _createdAt = "";

    public string DisplayName => IsActive ? $"{Name}  (active)" : Name;
}
