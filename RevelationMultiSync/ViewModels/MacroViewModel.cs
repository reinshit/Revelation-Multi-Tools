using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Dispatching;
using RevelationMultiSync.Core.Models;
using RevelationMultiSync.Core.Services;
using RevelationMultiSync.Services;

namespace RevelationMultiSync.ViewModels;

public sealed partial class MacroViewModel : ObservableObject
{
    private readonly ISyncEngine _engine;
    private readonly SyncViewModel _sync;
    private readonly LogService _log;
    private readonly DispatcherQueue _dispatcher;
    private MacroPlayer? _player;

    public ObservableCollection<string> Macros { get; } = new();
    public string[] Speeds { get; } = { "0.5", "1", "1.5", "2", "4" };

    [ObservableProperty] private string macroName = "";
    [ObservableProperty] private string? selectedMacro;
    [ObservableProperty] private double loops = 1;
    [ObservableProperty] private double delay = 2.0;
    [ObservableProperty] private string speed = "1";
    [ObservableProperty] private bool playOnMaster = true;
    [ObservableProperty] private bool recording;
    [ObservableProperty] private string recordLabel = "Record";

    public MacroViewModel(ISyncEngine engine, SyncViewModel sync, LogService log)
    {
        _engine = engine;
        _sync = sync;  // resolving this singleton also ensures the hook engine is started
        _log = log;
        _dispatcher = DispatcherQueue.GetForCurrentThread();
        RefreshMacros();
    }

    public void RefreshMacros()
    {
        Macros.Clear();
        foreach (string path in MacroStore.List(AppPaths.MacroDir))
            Macros.Add(Path.GetFileNameWithoutExtension(path));
    }

    [RelayCommand]
    public void ToggleRecord()
    {
        if (!Recording)
        {
            if (_sync.CurrentMaster is null) { _log.Log("Pick a master window first (Sync page)."); return; }
            _engine.StartRecording();
            Recording = true;
            RecordLabel = "Stop & Save";
            _log.Log("Recording input on the master window… (Ctrl+Alt+R to stop)");
        }
        else
        {
            IReadOnlyList<InputEvent> events = _engine.StopRecording();
            Recording = false;
            RecordLabel = "Record";
            if (events.Count == 0) { _log.Log("Empty recording, nothing saved."); return; }
            string path = MacroStore.Save(AppPaths.MacroDir, MacroName, events);
            _log.Log($"Macro saved: {Path.GetFileName(path)} ({events.Count} events).");
            RefreshMacros();
        }
    }

    [RelayCommand]
    private void Play()
    {
        if (string.IsNullOrEmpty(SelectedMacro)) { _log.Log("Select a macro from the list first."); return; }
        if (_player is { IsRunning: true }) { _log.Log("Another macro is still running."); return; }

        var targets = _sync.PlaybackTargets(PlayOnMaster);
        if (targets.Count == 0) { _log.Log("No target window (set a master / join windows on the Sync page)."); return; }

        string path = Path.Combine(AppPaths.MacroDir, SelectedMacro + ".json");
        List<InputEvent> events;
        try { events = MacroStore.Load(path); }
        catch (Exception ex) { _log.Log($"Failed to load macro: {ex.Message}"); return; }

        double speed = double.TryParse(Speed, NumberStyles.Any, CultureInfo.InvariantCulture, out double s) ? s : 1.0;
        _player = new MacroPlayer(events, targets, (int)Loops, Delay, speed,
            onDone: reason => _dispatcher.TryEnqueue(() => _log.Log($"Macro playback {reason}.")));
        _player.Start();
        _log.Log($"Playing '{SelectedMacro}' on {targets.Count} window(s), {(int)Loops}x.");
    }

    [RelayCommand]
    public void Stop() => _player?.Stop();

    [RelayCommand]
    private void Delete()
    {
        if (string.IsNullOrEmpty(SelectedMacro)) return;
        try { File.Delete(Path.Combine(AppPaths.MacroDir, SelectedMacro + ".json")); } catch { }
        RefreshMacros();
    }

    [RelayCommand]
    private void OpenFolder()
    {
        Directory.CreateDirectory(AppPaths.MacroDir);
        try { Process.Start(new ProcessStartInfo { FileName = AppPaths.MacroDir, UseShellExecute = true }); } catch { }
    }
}
