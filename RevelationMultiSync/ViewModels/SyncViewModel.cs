using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using RevelationMultiSync.Core.Models;
using RevelationMultiSync.Core.Services;
using RevelationMultiSync.Services;

namespace RevelationMultiSync.ViewModels;

public sealed partial class SyncViewModel : ObservableObject
{
    private readonly IWin32InteropService _win32;
    private readonly ISyncEngine _engine;
    private readonly LogService _log;
    private readonly DispatcherQueue _dispatcher;

    public ObservableCollection<WindowRow> Windows { get; } = new();

    [ObservableProperty] private bool includeAll;
    [ObservableProperty] private string titleFilter = "";
    [ObservableProperty] private bool syncMouseMove = true;
    [ObservableProperty] private bool injectMode;
    [ObservableProperty] private string masterText = "Master:  —";
    [ObservableProperty] private string slavesText = "Slaves:  0";
    [ObservableProperty] private bool syncRunning;
    [ObservableProperty] private string syncButtonText = "Start Sync";
    [ObservableProperty] private WindowRow? selectedRow;

    private nint _masterHwnd;

    public SyncViewModel(IWin32InteropService win32, ISyncEngine engine, LogService log)
    {
        _win32 = win32;
        _engine = engine;
        _log = log;
        _dispatcher = DispatcherQueue.GetForCurrentThread();

        _engine.SyncMouseMove = SyncMouseMove;
        _engine.Notify += OnEngineNotify;
        string err = _engine.Start();
        _log.Log(string.IsNullOrEmpty(err) ? "Input hooks active." : err);

        Scan();
    }

    partial void OnSyncMouseMoveChanged(bool value) => _engine.SyncMouseMove = value;
    partial void OnIncludeAllChanged(bool value) => Scan();

    [RelayCommand]
    private void Scan()
    {
        foreach (WindowRow row in Windows) row.PropertyChanged -= OnRowChanged;
        Windows.Clear();

        foreach (GameWindow w in _win32.FindGameWindows(IncludeAll, TitleFilter ?? ""))
        {
            var row = new WindowRow(w) { IsMaster = w.Hwnd == _masterHwnd };
            row.PropertyChanged += OnRowChanged;
            Windows.Add(row);
        }

        if (Windows.All(r => r.Hwnd != _masterHwnd))
            _masterHwnd = 0;
        PushTargets();
        _log.Log($"Found {Windows.Count} window(s).");
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(WindowRow.IsIncluded))
            PushTargets();
    }

    [RelayCommand]
    private void SetMaster()
    {
        WindowRow? row = SelectedRow;
        if (row is null) { _log.Log("Select a window first (click a row)."); return; }
        _masterHwnd = row.Hwnd;
        foreach (WindowRow r in Windows) r.IsMaster = r.Hwnd == _masterHwnd;
        row.IsIncluded = true;
        PushTargets();
        _log.Log($"Master set:  {row.Title}");
    }

    [RelayCommand]
    private void ToggleSync()
    {
        if (SyncRunning) { StopSync(); return; }

        GameWindow? master = Windows.FirstOrDefault(r => r.Hwnd == _masterHwnd)?.Window;
        if (master is null) { _log.Log("Pick a master window first (select a row, then Set master)."); return; }
        var slaves = Windows.Where(r => r.IsIncluded && r.Hwnd != _masterHwnd).Select(r => r.Window).ToList();
        if (slaves.Count == 0) { _log.Log("No other windows are joined yet."); return; }

        PushTargets();
        _engine.InjectMode = InjectMode;

        if (InjectMode)
        {
            _log.Log($"Injecting {slaves.Count} slave window(s)…");
            SyncButtonText = "Injecting…";
            Task.Run(() =>
            {
                var results = _engine.ArmInjection(slaves);
                _dispatcher.TryEnqueue(() => OnArmed(results));
            });
        }
        else
        {
            StartSync(slaves.Count);
        }
    }

    private void OnArmed(IReadOnlyList<(GameWindow Slave, bool Ok, string Message)> results)
    {
        int ok = 0;
        foreach (var (slave, good, msg) in results)
        {
            _log.Log((good ? "OK    " : "FAIL  ") + $"{slave.Title}: {msg}");
            if (good) ok++;
        }
        if (ok > 0)
        {
            StartSync(ok);
        }
        else
        {
            SyncButtonText = "Start Sync";
            _log.Log("No slave is ready. If the game runs as Administrator, run this app as Administrator too.");
        }
    }

    private void StartSync(int count)
    {
        _engine.SyncEnabled = true;
        SyncRunning = true;
        SyncButtonText = "Stop Sync";
        string mode = _engine.InjectMode ? $"injection, {count} slave(s)" : $"{count} window(s)";
        GameWindow? master = Windows.FirstOrDefault(r => r.Hwnd == _masterHwnd)?.Window;
        _log.Log($"Sync ON ({mode}):  master {master?.Title}.");
    }

    private void StopSync()
    {
        _engine.SyncEnabled = false;
        if (_engine.InjectMode) _engine.ClearInjection();
        SyncRunning = false;
        SyncButtonText = "Start Sync";
        _log.Log("Sync stopped.");
    }

    private void PushTargets()
    {
        GameWindow? master = Windows.FirstOrDefault(r => r.Hwnd == _masterHwnd)?.Window;
        var slaves = Windows.Where(r => r.IsIncluded && r.Hwnd != _masterHwnd).Select(r => r.Window).ToList();
        _engine.SetTargets(master, slaves);
        MasterText = "Master:  " + (master?.Title ?? "—");
        SlavesText = "Slaves:  " + slaves.Count;
    }

    // --- shared state for the Macro / Layout pages ---
    public Core.Models.GameWindow? CurrentMaster
        => Windows.FirstOrDefault(r => r.Hwnd == _masterHwnd)?.Window;

    public IReadOnlyList<Core.Models.GameWindow> IncludedWindows()
        => Windows.Where(r => r.IsIncluded).Select(r => r.Window).ToList();

    public IReadOnlyList<nint> PlaybackTargets(bool includeMaster)
    {
        var list = Windows.Where(r => r.IsIncluded && r.Hwnd != _masterHwnd).Select(r => r.Hwnd).ToList();
        if (includeMaster && CurrentMaster is not null)
            list.Insert(0, _masterHwnd);
        return list;
    }

    private void OnEngineNotify(string kind, string text)
    {
        _dispatcher.TryEnqueue(() =>
        {
            if (kind == "log") _log.Log(text);
            else if (kind == "hotkey") HandleHotkey(text);
        });
    }

    private void HandleHotkey(string action)
    {
        switch (action)
        {
            case "toggle_sync":
                ToggleSync();
                break;
            case "toggle_record":
                App.Services.GetService<MacroViewModel>()?.ToggleRecord();
                break;
            case "stop_playback":
                App.Services.GetService<MacroViewModel>()?.Stop();
                break;
        }
    }
}
