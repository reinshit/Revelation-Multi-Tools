using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RevelationMultiSync.Core.Services;
using RevelationMultiSync.Services;

namespace RevelationMultiSync.ViewModels;

public sealed partial class LayoutViewModel : ObservableObject
{
    private readonly IWin32InteropService _win32;
    private readonly CaptionRenamer _renamer;
    private readonly SyncViewModel _sync;
    private readonly LogService _log;

    [ObservableProperty] private double columns = 4;
    [ObservableProperty] private double left;
    [ObservableProperty] private double top;
    [ObservableProperty] private double width;
    [ObservableProperty] private double height;
    [ObservableProperty] private double gap;
    [ObservableProperty] private string renamePattern = "AutoSync {n}";

    public LayoutViewModel(IWin32InteropService win32, CaptionRenamer renamer, SyncViewModel sync, LogService log)
    {
        _win32 = win32;
        _renamer = renamer;
        _sync = sync;
        _log = log;
    }

    [RelayCommand]
    private void Arrange()
    {
        var wins = _sync.IncludedWindows();
        if (wins.Count == 0) { _log.Log("No windows to arrange (scan + join on the Sync page)."); return; }
        int moved = _win32.Arrange(wins, (int)Columns, (int)Left, (int)Top, (int)Width, (int)Height, (int)Gap);
        _log.Log($"Arranged {moved} window(s) in {(int)Columns} column(s).");
    }

    [RelayCommand]
    private void Rename()
    {
        _renamer.Rename(_sync.IncludedWindows(), string.IsNullOrEmpty(RenamePattern) ? "Window {n}" : RenamePattern);
        _log.Log("Window titles renamed.");
    }

    [RelayCommand]
    private void RestoreNames()
    {
        int n = _renamer.Restore();
        _log.Log($"{n} title(s) restored.");
    }
}
