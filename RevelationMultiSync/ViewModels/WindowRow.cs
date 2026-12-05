using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml;
using RevelationMultiSync.Core.Models;

namespace RevelationMultiSync.ViewModels;

/// <summary>One window in the Sync list: include checkbox + master flag.</summary>
public sealed partial class WindowRow : ObservableObject
{
    public GameWindow Window { get; }

    public nint Hwnd => Window.Hwnd;
    public string Title => string.IsNullOrEmpty(Window.Title) ? "(no title)" : Window.Title;
    public string Subtitle => $"{Window.Kind}  ·  {Window.Process}  ·  pid {Window.Pid}";

    [ObservableProperty] private bool isIncluded = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MasterVisibility))]
    private bool isMaster;

    public Visibility MasterVisibility => IsMaster ? Visibility.Visible : Visibility.Collapsed;

    public WindowRow(GameWindow window) => Window = window;
}
