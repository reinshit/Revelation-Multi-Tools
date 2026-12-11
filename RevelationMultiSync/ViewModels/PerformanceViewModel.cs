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

    // Lite is now a fixed "max RAM" preset — no manual tuning. litebox applies the aggressive
    // quality/mip/unload values from its own defaults; the app only drives render + lite per row.
    private const int LiteFps = 30;

    [ObservableProperty] private double lockRamMb = 1024;   // Lock RAM hard-cap (MB), default 1 GB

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
                row.Locked = old.Locked;
                row.LockLabel = old.LockLabel;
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
                    _log.Log($"[perf] injected pid {pid} (Lite max{(row.Render ? "" : ", render off")}).");
                    // Lite includes a physical-RAM trim: do it a few seconds after lite + the first
                    // asset-unload have run, so the memory that got freed is what gets paged out.
                    Task.Run(async () =>
                    {
                        await Task.Delay(4000);
                        try
                        {
                            if (_perf.TrimWorkingSet(pid))
                                _dispatcher.TryEnqueue(() => _log.Log($"[perf] pid {pid} RAM trimmed."));
                        }
                        catch { }
                    });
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
            if (ok)
            {
                row.Suspended = true;
                row.SuspendLabel = "Resume";
                try { _perf.TrimWorkingSet(row.Pid); } catch { }  // page out the frozen process now
            }
            _log.Log(ok ? $"[perf] pid {row.Pid} suspended + trimmed." : $"[perf] suspend pid {row.Pid} failed.");
        }
    }

    // Lock = hard-cap physical RAM at the global cap (MB) WITHOUT suspending — the game/bot keeps
    // running but RAM can't climb past the cap. Best for idle/background boxes.
    public void ToggleLock(PerfRow row)
    {
        if (row.Locked)
        {
            bool ok = _perf.UnlockWorkingSet(row.Pid);
            row.Locked = false;
            row.LockLabel = "Lock";
            _log.Log(ok ? $"[perf] pid {row.Pid} RAM unlocked." : $"[perf] unlock pid {row.Pid} failed.");
        }
        else
        {
            int mb = (int)LockRamMb;
            if (mb < 64) mb = 64;
            bool ok = _perf.LockWorkingSet(row.Pid, mb);
            if (ok) { row.Locked = true; row.LockLabel = "Unlock"; }
            _log.Log(ok ? $"[perf] pid {row.Pid} RAM locked at {mb} MB (no suspend)." : $"[perf] lock pid {row.Pid} failed.");
        }
    }

    public void ReleaseAll()
    {
        foreach (PerfRow row in Windows)
        {
            if (row.Suspended) { try { _perf.Resume(row.Pid); } catch { } row.Suspended = false; }
            if (row.Hidden) { try { _perf.ShowWindow(row.Hwnd); } catch { } row.Hidden = false; }
            if (row.Locked) { try { _perf.UnlockWorkingSet(row.Pid); } catch { } row.Locked = false; }
            if (row.Injected)
            {
                try
                {
                    _perf.WriteControl(row.Pid, new LiteControl
                    {
                        Render = true, Lite = row.Lite, Fps = LiteFps,
                        ResScale = 1.0, FarClip = 0, TexBudget = 0,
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
            // Fixed "max RAM" preset — litebox supplies the aggressive quality/mip/unload itself.
            _perf.WriteControl(row.Pid, new LiteControl
            {
                Render = row.Render,
                Lite = row.Lite,
                Fps = LiteFps,
                ResScale = 1.0,
                FarClip = 0,
                TexBudget = 0,
            });
        }
        catch (Exception ex)
        {
            _log.Log($"[perf] write failed pid {row.Pid}: {ex.Message}");
        }
    }
}
