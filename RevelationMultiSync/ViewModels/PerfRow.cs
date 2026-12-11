using CommunityToolkit.Mvvm.ComponentModel;
using RevelationMultiSync.Core.Models;

namespace RevelationMultiSync.ViewModels;

/// <summary>One game window in the Performance list.</summary>
public sealed partial class PerfRow : ObservableObject
{
    public GameWindow Window { get; }

    public nint Hwnd => Window.Hwnd;
    public int Pid => Window.Pid;
    public string Title => string.IsNullOrEmpty(Window.Title) ? "(no title)" : Window.Title;
    public string Subtitle => $"{Window.Process}  ·  pid {Pid}";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanInject))]
    [NotifyPropertyChangedFor(nameof(InjectLabel))]
    private bool injected;

    [ObservableProperty] private bool render = true;
    [ObservableProperty] private bool lite = true;
    [ObservableProperty] private string hideLabel = "Hide";
    [ObservableProperty] private string suspendLabel = "Suspend";
    [ObservableProperty] private string lockLabel = "Lock";

    public bool Hidden { get; set; }
    public bool Suspended { get; set; }
    public bool Locked { get; set; }

    public bool CanInject => !Injected;
    public string InjectLabel => Injected ? "Injected" : "Inject";

    public PerfRow(GameWindow window) => Window = window;
}
