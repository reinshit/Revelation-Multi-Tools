using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Dispatching;
using RevelationMultiSync.Core.Models;
using RevelationMultiSync.Core.Services;
using RevelationMultiSync.Services;

namespace RevelationMultiSync.ViewModels;

public sealed partial class PerformanceViewModel : ObservableObject
{
    private readonly IWin32InteropService _win32;
    private readonly IPerfController _perf;
    private readonly LogService _log;
    private readonly DispatcherQueue _dispatcher;
    private readonly HashSet<int> _injecting = new();

    public ObservableCollection<PerfRow> Windows { get; } = new();

    [ObservableProperty] private bool autoInject;
    [ObservableProperty] private double globalFps = 30;
    [ObservableProperty] private double globalResScale = 1.0;
    [ObservableProperty] private double globalFarClip = 0;

    public PerformanceViewModel(IWin32InteropService win32, IPerfController perf, LogService log)
    {
        _win32 = win32;
        _perf = perf;
        _log = log;
        _dispatcher = DispatcherQueue.GetForCurrentThread();
    }

    [RelayCommand]
    public void Rescan()
    {
        // Prefer the game (tym.exe); fall back to all windows if none match.
        var all = _win32.FindGameWindows(includeAll: true);
        var game = all.Where(w => w.Process.Contains("tym", StringComparison.OrdinalIgnoreCase)).ToList();
        var found = game.Count > 0 ? game : all.ToList();

        var prev = Windows.GroupBy(r => r.Pid).ToDictionary(g => g.Key, g => g.First());
        Windows.Clear();
        foreach (GameWindow w in found)
        {
            var row = new PerfRow(w);
            if (prev.TryGetValue(w.Pid, out PerfRow? old))
            {
                row.Injected = old.Injected;
                row.Render = old.Render;
                row.Lite = old.Lite;
                row.Hidden = old.Hidden;
                row.Suspended = old.Suspended;
                row.HideLabel = old.HideLabel;
                row.SuspendLabel = old.SuspendLabel;
            }
            Windows.Add(row);
            if (AutoInject && !row.Injected && !_injecting.Contains(w.Pid))
                Inject(row);
        }
    }

    public void Inject(PerfRow row)
    {
        if (row.Injected || _injecting.Contains(row.Pid)) return;
        _injecting.Add(row.Pid);
        int pid = row.Pid;
        Task.Run(() =>
        {
            string err = "";
            try { _perf.InjectLitebox(pid); }
            catch (Exception ex) { err = ex.Message; }
            _dispatcher.TryEnqueue(() =>
            {
                _injecting.Remove(pid);
                if (err.Length == 0)
                {
                    row.Injected = true;
                    WriteRow(row);
                    _log.Log($"[perf] injected pid {pid}  (fps={(int)GlobalFps} res={GlobalResScale:0.0} far={(int)GlobalFarClip}).");
                }
                else
                {
                    _log.Log($"[perf] inject pid {pid} failed: {err}");
                }
            });
        });
    }

    public void OnRowRenderChanged(PerfRow row)
    {
        WriteRow(row);
        _log.Log($"[perf] pid {row.Pid}: render={(row.Render ? 1 : 0)}");
    }

    public void OnRowLiteChanged(PerfRow row)
    {
        WriteRow(row);
        _log.Log($"[perf] pid {row.Pid}: lite={(row.Lite ? 1 : 0)}");
    }

    public void ToggleHide(PerfRow row)
    {
        if (row.Hidden)
        {
            _perf.ShowWindow(row.Hwnd);
            row.Hidden = false;
            row.HideLabel = "Hide";
            _log.Log($"[perf] pid {row.Pid} shown.");
        }
        else
        {
            _perf.HideWindow(row.Hwnd);
            row.Hidden = true;
            row.HideLabel = "Show";
            _log.Log($"[perf] pid {row.Pid} hidden.");
        }
    }

    public void ToggleSuspend(PerfRow row)
    {
        if (row.Suspended)
        {
            bool ok = _perf.Resume(row.Pid);
            row.Suspended = false;
            row.SuspendLabel = "Suspend";
            _log.Log(ok ? $"[perf] pid {row.Pid} resumed." : $"[perf] resume pid {row.Pid} failed.");
        }
        else
        {
            bool ok = _perf.Suspend(row.Pid);
            if (ok) { row.Suspended = true; row.SuspendLabel = "Resume"; }
            _log.Log(ok ? $"[perf] pid {row.Pid} suspended." : $"[perf] suspend pid {row.Pid} failed.");
        }
    }

    [RelayCommand]
    public void ApplyGlobal()
    {
        int n = 0;
        foreach (PerfRow row in Windows.Where(r => r.Injected))
        {
            WriteRow(row);
            n++;
        }
        _log.Log(n > 0
            ? $"[perf] applied to {n} instance(s): fps={(int)GlobalFps} res={GlobalResScale:0.0} far={(int)GlobalFarClip}."
            : "[perf] nothing injected yet.");
    }

    public void ReleaseAll()
    {
        foreach (PerfRow row in Windows)
        {
            if (row.Suspended) { try { _perf.Resume(row.Pid); } catch { } row.Suspended = false; }
            if (row.Hidden) { try { _perf.ShowWindow(row.Hwnd); } catch { } row.Hidden = false; }
            if (row.Injected)
            {
                try
                {
                    _perf.WriteControl(row.Pid, new LiteControl
                    {
                        Render = true, Lite = row.Lite, Fps = (int)GlobalFps,
                        ResScale = GlobalResScale, FarClip = (int)GlobalFarClip,
                    });
                }
                catch { }
            }
        }
    }

    private void WriteRow(PerfRow row)
    {
        try
        {
            _perf.WriteControl(row.Pid, new LiteControl
            {
                Render = row.Render,
                Lite = row.Lite,
                Fps = (int)GlobalFps,
                ResScale = GlobalResScale,
                FarClip = (int)GlobalFarClip,
            });
        }
        catch (Exception ex)
        {
            _log.Log($"[perf] write failed pid {row.Pid}: {ex.Message}");
        }
    }
}
