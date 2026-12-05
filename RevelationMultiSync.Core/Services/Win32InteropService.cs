using System.Text;
using RevelationMultiSync.Core.Interop;
using RevelationMultiSync.Core.Models;

namespace RevelationMultiSync.Core.Services;

// TRACK 1a — port of autosync/win32.py + windows.py + layout.py.
public sealed class Win32InteropService : IWin32InteropService
{
    private static readonly Dictionary<string, string> KnownEmulators = new(StringComparer.OrdinalIgnoreCase)
    {
        ["hd-player.exe"] = "BlueStacks",
        ["bluestacks.exe"] = "BlueStacks",
        ["dnplayer.exe"] = "LDPlayer",
        ["ldplayer.exe"] = "LDPlayer",
        ["nox.exe"] = "NoxPlayer",
        ["memu.exe"] = "MEmu",
        ["mumuplayer.exe"] = "MuMu",
        ["mumunxdevice.exe"] = "MuMu",
    };

    public IReadOnlyList<GameWindow> FindGameWindows(
        bool includeAll = false, string titleFilter = "", IEnumerable<string>? extraProcesses = null)
    {
        uint ownPid = WindowInterop.GetCurrentProcessId();
        var extra = new HashSet<string>(
            (extraProcesses ?? Enumerable.Empty<string>()).Select(s => s.ToLowerInvariant()));
        string needle = (titleFilter ?? string.Empty).Trim().ToLowerInvariant();
        var imageCache = new Dictionary<uint, string>();
        var results = new List<GameWindow>();

        foreach (nint hwnd in ListTopWindows())
        {
            WindowInterop.GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == ownPid)
                continue;
            if (!imageCache.TryGetValue(pid, out string? image))
            {
                image = ProcessImage(pid);
                imageCache[pid] = image;
            }
            string exe = Path.GetFileName(image).ToLowerInvariant();
            string kind = KnownEmulators.TryGetValue(exe, out string? known)
                ? known
                : (extra.Contains(exe) ? "Custom" : string.Empty);
            string title = WindowText(hwnd);

            if (needle.Length > 0 && !title.ToLowerInvariant().Contains(needle) && !exe.Contains(needle))
                continue;
            if (kind.Length == 0 && !includeAll && needle.Length == 0)
                continue;

            results.Add(new GameWindow(
                hwnd, title, ClassNameOf(hwnd), (int)pid,
                exe.Length > 0 ? exe : "?",
                kind.Length > 0 ? kind : "Window")
            {
                Alive = WindowInterop.IsWindow(hwnd),
            });
        }

        results.Sort((a, b) =>
        {
            int c = (a.Kind == "Window").CompareTo(b.Kind == "Window");
            if (c != 0) return c;
            c = string.CompareOrdinal(a.Title.ToLowerInvariant(), b.Title.ToLowerInvariant());
            if (c != 0) return c;
            return a.Hwnd.CompareTo(b.Hwnd);
        });
        return results;
    }

    public (int X, int Y, int Width, int Height) WindowRect(nint hwnd)
    {
        WindowInterop.GetWindowRect(hwnd, out WindowInterop.RECT r);
        return (r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
    }

    public (int X, int Y, int Width, int Height) ClientRectScreen(nint hwnd)
    {
        WindowInterop.GetClientRect(hwnd, out WindowInterop.RECT r);
        var p = new WindowInterop.POINT { X = 0, Y = 0 };
        WindowInterop.ClientToScreen(hwnd, ref p);
        return (p.X, p.Y, r.Right - r.Left, r.Bottom - r.Top);
    }

    public void ShowWindow(nint hwnd, bool show)
        => WindowInterop.ShowWindow(hwnd, show ? WindowInterop.SW_SHOW : WindowInterop.SW_HIDE);

    public int Arrange(IReadOnlyList<GameWindow> windows,
        int columns, int left, int top, int width = 0, int height = 0, int gap = 0)
    {
        var alive = windows.Where(w => WindowInterop.IsWindow(w.Hwnd)).ToList();
        foreach (var w in alive)
            if (WindowInterop.IsIconic(w.Hwnd))
                WindowInterop.ShowWindow(w.Hwnd, WindowInterop.SW_RESTORE);

        bool keepSize = width <= 0 || height <= 0;
        int cellW, cellH;
        if (keepSize)
        {
            var sizes = alive.Select(w => WindowRect(w.Hwnd)).ToList();
            cellW = sizes.Count > 0 ? sizes.Max(s => s.Width) : 0;
            cellH = sizes.Count > 0 ? sizes.Max(s => s.Height) : 0;
        }
        else
        {
            cellW = width;
            cellH = height;
        }

        uint flags = WindowInterop.SWP_NOZORDER | WindowInterop.SWP_NOACTIVATE
            | (keepSize ? WindowInterop.SWP_NOSIZE : 0u);
        int cols = Math.Max(1, columns);
        int moved = 0;
        for (int i = 0; i < alive.Count; i++)
        {
            int x = left + (i % cols) * (cellW + gap);
            int y = top + (i / cols) * (cellH + gap);
            if (WindowInterop.SetWindowPos(alive[i].Hwnd, 0, x, y, cellW, cellH, flags))
                moved++;
        }
        return moved;
    }

    public void SetCaption(nint hwnd, string title) => WindowInterop.SetWindowTextW(hwnd, title);

    public bool IsAdmin()
    {
        try { return WindowInterop.IsUserAnAdmin(); }
        catch { return false; }
    }

    public void SetDpiAware()
    {
        // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 == (HANDLE)-4.
        // WinUI already sets DPI awareness for the UI; this is a best-effort for Core-only hosts.
        try { WindowInterop.SetProcessDpiAwarenessContext(-4); }
        catch { /* ignore */ }
    }

    // --- helpers (port of win32.py / windows.py) ---------------------------------
    private static List<nint> ListTopWindows()
    {
        var found = new List<nint>();
        WindowInterop.EnumWindowsProc cb = (hwnd, _) =>
        {
            if (IsCandidate(hwnd)) found.Add(hwnd);
            return true;
        };
        WindowInterop.EnumWindows(cb, 0);
        GC.KeepAlive(cb);
        return found;
    }

    private static bool IsCandidate(nint hwnd)
    {
        if (!WindowInterop.IsWindowVisible(hwnd)) return false;
        if (WindowInterop.GetWindow(hwnd, WindowInterop.GW_OWNER) != 0) return false;
        if (((long)WindowInterop.GetWindowLongPtr(hwnd, WindowInterop.GWL_EXSTYLE)
             & WindowInterop.WS_EX_TOOLWINDOW) != 0) return false;
        return WindowInterop.GetWindowTextLengthW(hwnd) > 0;
    }

    private static string WindowText(nint hwnd)
    {
        int len = WindowInterop.GetWindowTextLengthW(hwnd);
        var sb = new StringBuilder(len + 1);
        WindowInterop.GetWindowTextW(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    private static string ClassNameOf(nint hwnd)
    {
        var sb = new StringBuilder(256);
        WindowInterop.GetClassNameW(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    private static string ProcessImage(uint pid)
    {
        nint h = WindowInterop.OpenProcess(WindowInterop.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (h == 0) return string.Empty;
        try
        {
            uint size = 1024;
            var sb = new StringBuilder((int)size);
            return WindowInterop.QueryFullProcessImageNameW(h, 0, sb, ref size) ? sb.ToString() : string.Empty;
        }
        finally
        {
            WindowInterop.CloseHandle(h);
        }
    }
}
