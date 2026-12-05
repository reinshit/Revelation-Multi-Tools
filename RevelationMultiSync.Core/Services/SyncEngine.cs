using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using RevelationMultiSync.Core.Interop;
using RevelationMultiSync.Core.Models;

namespace RevelationMultiSync.Core.Services;

// Phase 3 — port of autosync/sync.py (HookThread + SyncEngine).
// LL mouse/keyboard hooks observe real input; while the master is foreground, each event is
// normalised against the master and posted as a window message to every slave (or sent through
// the injected syncinput.dll pipe in injection mode). Hook callbacks only enqueue; a worker
// thread does the window work so the hooks never slow the system's input.
public sealed class SyncEngine : ISyncEngine
{
    // Ctrl+Alt+<key> global hotkeys, handled inside the keyboard hook.
    private static readonly Dictionary<uint, string> Hotkeys = new()
    {
        [0x53] = "toggle_sync",    // S
        [0x52] = "toggle_record",  // R
        [0x58] = "stop_playback",  // X
    };

    private static readonly Dictionary<uint, uint> ButtonBits = new()
    {
        [SyncInterop.WM_LBUTTONDOWN] = SyncInterop.MK_LBUTTON,
        [SyncInterop.WM_LBUTTONUP] = SyncInterop.MK_LBUTTON,
        [SyncInterop.WM_RBUTTONDOWN] = SyncInterop.MK_RBUTTON,
        [SyncInterop.WM_RBUTTONUP] = SyncInterop.MK_RBUTTON,
        [SyncInterop.WM_MBUTTONDOWN] = SyncInterop.MK_MBUTTON,
        [SyncInterop.WM_MBUTTONUP] = SyncInterop.MK_MBUTTON,
    };

    private static readonly HashSet<uint> ButtonDown = new()
    {
        SyncInterop.WM_LBUTTONDOWN, SyncInterop.WM_RBUTTONDOWN, SyncInterop.WM_MBUTTONDOWN,
    };

    private readonly IInjectorService _injector;
    private readonly string _syncInputDll;

    private readonly SyncInterop.HookProc _mouseProc;
    private readonly SyncInterop.HookProc _keyProc;
    private nint _mouseHook, _keyHook;
    private uint _hookTid;
    private Thread? _hookThread;
    private Thread? _workerThread;
    private readonly ManualResetEventSlim _installed = new(false);
    private string _hookError = "";
    private volatile bool _running;

    private readonly BlockingCollection<WorkItem> _queue = new(4096);

    private readonly object _lock = new();
    private GameWindow? _master;
    private List<GameWindow> _slaves = new();
    private readonly Dictionary<nint, PipeClient> _pipes = new();   // keyed by slave hwnd
    private volatile Recorder? _recorder;

    private uint _buttons;
    private double _lastMove;
    private readonly HashSet<uint> _swallowed = new();
    private readonly HashSet<nint> _blocked = new();

    public event Action<string, string>? Notify;

    public bool SyncEnabled { get; set; }
    public bool SyncMouseMove { get; set; } = true;
    public bool InjectMode { get; set; }
    public double MoveIntervalSeconds { get; set; } = 1.0 / 60.0;

    public SyncEngine(IInjectorService injector, string syncInputDllPath)
    {
        _injector = injector;
        _syncInputDll = syncInputDllPath;
        _mouseProc = MouseCallback;
        _keyProc = KeyCallback;
    }

    public bool HooksActive => _installed.IsSet && string.IsNullOrEmpty(_hookError);

    private static double Now() => (double)Stopwatch.GetTimestamp() / Stopwatch.Frequency;

    private static bool KeyDown(int vk) => (SyncInterop.GetAsyncKeyState(vk) & 0x8000) != 0;

    private static bool IsAlive(GameWindow w) => WindowInterop.IsWindow(w.Hwnd);

    // --- lifecycle ---------------------------------------------------------------
    public string Start()
    {
        _running = true;
        _hookThread = new Thread(HookLoop) { IsBackground = true, Name = "input-hooks" };
        _hookThread.Start();
        _workerThread = new Thread(Work) { IsBackground = true, Name = "sync-worker" };
        _workerThread.Start();
        _installed.Wait(5000);
        return _hookError;
    }

    public void Shutdown()
    {
        _running = false;
        if (_hookTid != 0)
            SyncInterop.PostThreadMessageW(_hookTid, SyncInterop.WM_QUIT, 0, 0);
        if (!_queue.IsAddingCompleted)
            _queue.CompleteAdding();
    }

    public void Dispose()
    {
        try { CloseInjection(); } catch { }
        try { Shutdown(); } catch { }
    }

    private void HookLoop()
    {
        _hookTid = SyncInterop.GetCurrentThreadId();
        nint module = SyncInterop.GetModuleHandleW(null);
        _mouseHook = SyncInterop.SetWindowsHookExW(SyncInterop.WH_MOUSE_LL, _mouseProc, module, 0);
        _keyHook = SyncInterop.SetWindowsHookExW(SyncInterop.WH_KEYBOARD_LL, _keyProc, module, 0);
        if (_mouseHook == 0 || _keyHook == 0)
            _hookError = $"SetWindowsHookExW failed (error {Marshal.GetLastWin32Error()})";
        _installed.Set();

        while (SyncInterop.GetMessageW(out SyncInterop.MSG msg, 0, 0, 0) > 0)
        {
            SyncInterop.TranslateMessage(ref msg);
            SyncInterop.DispatchMessageW(ref msg);
        }

        if (_mouseHook != 0) SyncInterop.UnhookWindowsHookEx(_mouseHook);
        if (_keyHook != 0) SyncInterop.UnhookWindowsHookEx(_keyHook);
    }

    // --- hook callbacks (hook thread: keep fast) --------------------------------
    private nint MouseCallback(int code, nint wParam, nint lParam)
    {
        if (code == SyncInterop.HC_ACTION)
        {
            try
            {
                var info = Marshal.PtrToStructure<SyncInterop.MSLLHOOKSTRUCT>(lParam);
                OnMouse((uint)wParam, info.pt.X, info.pt.Y, info.mouseData, info.flags);
            }
            catch { /* never let an exception escape into the hook chain */ }
        }
        return SyncInterop.CallNextHookEx(0, code, wParam, lParam);
    }

    private nint KeyCallback(int code, nint wParam, nint lParam)
    {
        if (code == SyncInterop.HC_ACTION)
        {
            try
            {
                var info = Marshal.PtrToStructure<SyncInterop.KBDLLHOOKSTRUCT>(lParam);
                if (OnKey((uint)wParam, info.vkCode, info.scanCode, info.flags))
                    return 1;  // swallow our own hotkeys
            }
            catch { }
        }
        return SyncInterop.CallNextHookEx(0, code, wParam, lParam);
    }

    private void OnMouse(uint msg, int x, int y, uint data, uint flags)
    {
        if ((flags & SyncInterop.LLMHF_INJECTED) != 0 || !SyncInterop.MouseMessages.Contains(msg))
            return;
        _queue.TryAdd(new MouseItem(msg, x, y, data, Now()));
    }

    private bool OnKey(uint msg, uint vk, uint scan, uint flags)
    {
        if ((flags & SyncInterop.LLKHF_INJECTED) != 0)
            return false;
        bool down = msg is SyncInterop.WM_KEYDOWN or SyncInterop.WM_SYSKEYDOWN;
        if (!down && _swallowed.Contains(vk))
        {
            _swallowed.Remove(vk);
            return true;
        }
        if (down && Hotkeys.ContainsKey(vk) && KeyDown(SyncInterop.VK_CONTROL) && KeyDown(SyncInterop.VK_MENU))
        {
            _swallowed.Add(vk);
            _queue.TryAdd(new HotkeyItem(Hotkeys[vk]));
            return true;
        }
        _queue.TryAdd(new KeyItem(msg, vk, scan, flags, Now()));
        return false;
    }

    // --- worker ------------------------------------------------------------------
    private void Work()
    {
        foreach (WorkItem item in _queue.GetConsumingEnumerable())
        {
            if (!_running) break;
            try
            {
                switch (item)
                {
                    case HotkeyItem h: Notify?.Invoke("hotkey", h.Action); break;
                    case MouseItem m: HandleMouse(m.Msg, m.X, m.Y, m.Data, m.Stamp); break;
                    case KeyItem k: HandleKey(k.Msg, k.Vk, k.Scan, k.Flags, k.Stamp); break;
                }
            }
            catch (Exception ex)
            {
                Notify?.Invoke("log", $"Sync error: {ex.Message}");
            }
        }
    }

    private GameWindow? MasterActive()
    {
        GameWindow? master = _master;
        if (master is null || !(SyncEnabled || _recorder is not null))
            return null;
        if (!IsAlive(master))
            return null;
        nint foreground = SyncInterop.GetAncestor(SyncInterop.GetForegroundWindow(), SyncInterop.GA_ROOT);
        return foreground == master.Hwnd ? master : null;
    }

    private uint ModifierFlags()
    {
        uint flags = _buttons;
        if (KeyDown(SyncInterop.VK_SHIFT)) flags |= SyncInterop.MK_SHIFT;
        if (KeyDown(SyncInterop.VK_CONTROL)) flags |= SyncInterop.MK_CONTROL;
        return flags;
    }

    private void HandleMouse(uint msg, int x, int y, uint data, double stamp)
    {
        uint bit = ButtonBits.TryGetValue(msg, out uint b) ? b : 0;
        bool wasDragging = _buttons != 0;
        if (ButtonDown.Contains(msg)) _buttons |= bit;
        else if (bit != 0) _buttons &= ~bit;

        GameWindow? master = MasterActive();
        if (master is null) return;

        var (mx, my, mw, mh) = Mapping.ClientRectScreen(master.Hwnd);
        bool inside = mx <= x && x < mx + mw && my <= y && y < my + mh;
        if (!inside && !wasDragging) return;

        if (msg == SyncInterop.WM_MOUSEMOVE)
        {
            if (!SyncMouseMove && _buttons == 0) return;
            if (stamp - _lastMove < MoveIntervalSeconds) return;
            _lastMove = stamp;
        }

        int wheel = msg == SyncInterop.WM_MOUSEWHEEL
            ? unchecked((short)((data >> 16) & 0xFFFF))
            : 0;
        uint mk = ModifierFlags() | (ButtonDown.Contains(msg) ? bit : 0);
        if (!ButtonDown.Contains(msg) && bit != 0) mk &= ~bit;

        InputEvent ev = Mapping.NormalizeMouse(master.Hwnd, x, y, msg, mk, wheel);
        Emit(ev, stamp);
    }

    private void HandleKey(uint msg, uint vk, uint scan, uint flags, double stamp)
    {
        GameWindow? master = MasterActive();
        if (master is null) return;
        Emit(Mapping.NormalizeKey(master.Hwnd, msg, vk, scan, flags), stamp);
    }

    private void Emit(InputEvent ev, double stamp)
    {
        Recorder? recorder = _recorder;
        recorder?.Add(ev.Clone(), stamp);
        if (!SyncEnabled) return;

        List<GameWindow> slaves;
        lock (_lock) { slaves = _slaves.ToList(); }
        foreach (GameWindow slave in slaves)
        {
            if (InjectMode)
            {
                DeliverInjected(ev, slave);
                continue;
            }
            int error = Mapping.Dispatch(ev, slave.Hwnd);
            if (error == SyncInterop.ERROR_ACCESS_DENIED && !_blocked.Contains(slave.Hwnd))
            {
                _blocked.Add(slave.Hwnd);
                Notify?.Invoke("log",
                    $"Input to '{slave.Title}' is blocked by Windows (UIPI). The game runs as " +
                    "Administrator: run Revelation Multi Sync as Administrator too.");
            }
        }
    }

    // --- configuration -----------------------------------------------------------
    public void SetTargets(GameWindow? master, IReadOnlyList<GameWindow> slaves)
    {
        lock (_lock)
        {
            _master = master;
            _slaves = slaves.Where(s => master is null || s.Hwnd != master.Hwnd).ToList();
            _blocked.Clear();
            var live = _slaves.Select(s => s.Hwnd).ToHashSet();
            foreach (nint hwnd in _pipes.Keys.Where(h => !live.Contains(h)).ToList())
            {
                _pipes[hwnd].Dispose();
                _pipes.Remove(hwnd);
            }
        }
    }

    // --- injection delivery ------------------------------------------------------
    public IReadOnlyList<(GameWindow Slave, bool Ok, string Message)> ArmInjection(IReadOnlyList<GameWindow> slaves)
    {
        var results = new List<(GameWindow, bool, string)>();
        foreach (GameWindow slave in slaves)
        {
            if (!IsAlive(slave))
            {
                results.Add((slave, false, "window already closed"));
                continue;
            }
            try
            {
                _injector.Inject(slave.Pid, _syncInputDll);
            }
            catch (InjectionException ex)
            {
                results.Add((slave, false, ex.Message));
                continue;
            }

            PipeClient pipe;
            lock (_lock)
            {
                if (!_pipes.TryGetValue(slave.Hwnd, out pipe!))
                    pipe = new PipeClient(slave.Pid);
            }

            bool ok = pipe.Connected;
            for (int i = 0; i < 25 && !ok; i++)
            {
                if (pipe.Connect()) { ok = true; break; }
                Thread.Sleep(100);
            }

            if (ok && pipe.Configure(slave.Hwnd))
            {
                lock (_lock) { _pipes[slave.Hwnd] = pipe; }
                results.Add((slave, true, "siap"));
            }
            else
            {
                results.Add((slave, false, "DLL pipe did not open"));
            }
        }
        return results;
    }

    public void ClearInjection()
    {
        List<PipeClient> pipes;
        lock (_lock) { pipes = _pipes.Values.ToList(); }
        foreach (PipeClient p in pipes) p.Clear();
    }

    public void CloseInjection()
    {
        List<PipeClient> pipes;
        lock (_lock)
        {
            pipes = _pipes.Values.ToList();
            _pipes.Clear();
        }
        foreach (PipeClient p in pipes) { p.Clear(); p.Dispose(); }
    }

    private void DeliverInjected(InputEvent ev, GameWindow slave)
    {
        PipeClient? pipe;
        lock (_lock) { _pipes.TryGetValue(slave.Hwnd, out pipe); }
        if (pipe is null) return;

        if (ev.Kind == "mouse")
        {
            var (_, _, w, h) = Mapping.ClientRectScreen(slave.Hwnd);
            int cx = Math.Max(0, Math.Min(w - 1, (int)Math.Round(ev.Tfx * w)));
            int cy = Math.Max(0, Math.Min(h - 1, (int)Math.Round(ev.Tfy * h)));
            pipe.SendMouse(ev.Msg, cx, cy, ev.Mk, ev.Wheel);
        }
        else
        {
            pipe.SendKey(ev.Msg, ev.Vk, ev.Scan);
        }
    }

    // --- recording ---------------------------------------------------------------
    public void StartRecording() => _recorder = new Recorder();

    public IReadOnlyList<InputEvent> StopRecording()
    {
        Recorder? recorder = _recorder;
        _recorder = null;
        return recorder?.Take() ?? new List<InputEvent>();
    }

    // --- worker queue items ------------------------------------------------------
    private abstract record WorkItem;
    private sealed record MouseItem(uint Msg, int X, int Y, uint Data, double Stamp) : WorkItem;
    private sealed record KeyItem(uint Msg, uint Vk, uint Scan, uint Flags, double Stamp) : WorkItem;
    private sealed record HotkeyItem(string Action) : WorkItem;
}
