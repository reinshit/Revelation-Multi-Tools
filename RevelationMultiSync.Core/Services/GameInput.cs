using RevelationMultiSync.Core.Interop;

namespace RevelationMultiSync.Core.Services;

// Phase 5 — port of autosync/login/_input.py. Find the game window and send a real
// left-click at a fractional position inside its client area (resolution-proof).
internal static class GameInput
{
    public static List<int> FindPids(string name = "tym.exe")
    {
        var pids = new List<int>();
        nint snap = LoginInterop.CreateToolhelp32Snapshot(LoginInterop.TH32CS_SNAPPROCESS, 0);
        if (snap == 0 || snap == -1) return pids;
        try
        {
            var e = new LoginInterop.PROCESSENTRY32W
            {
                dwSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<LoginInterop.PROCESSENTRY32W>(),
            };
            bool ok = LoginInterop.Process32FirstW(snap, ref e);
            while (ok)
            {
                if (string.Equals(e.szExeFile, name, StringComparison.OrdinalIgnoreCase))
                    pids.Add((int)e.th32ProcessID);
                ok = LoginInterop.Process32NextW(snap, ref e);
            }
        }
        finally
        {
            LoginInterop.CloseHandle(snap);
        }
        return pids;
    }

    public static nint FindMainWindow(int pid)
    {
        nint best = 0;
        long bestArea = 0;
        WindowInterop.EnumWindowsProc cb = (hwnd, _) =>
        {
            WindowInterop.GetWindowThreadProcessId(hwnd, out uint p);
            if (p == (uint)pid && WindowInterop.IsWindowVisible(hwnd))
            {
                WindowInterop.GetClientRect(hwnd, out WindowInterop.RECT r);
                long area = (long)(r.Right - r.Left) * (r.Bottom - r.Top);
                if (area > bestArea) { best = hwnd; bestArea = area; }
            }
            return true;
        };
        WindowInterop.EnumWindows(cb, 0);
        GC.KeepAlive(cb);
        return best;
    }

    private static (int X, int Y, int W, int H) ClientRectScreen(nint hwnd)
    {
        WindowInterop.GetClientRect(hwnd, out WindowInterop.RECT r);
        var p = new WindowInterop.POINT { X = 0, Y = 0 };
        WindowInterop.ClientToScreen(hwnd, ref p);
        return (p.X, p.Y, r.Right - r.Left, r.Bottom - r.Top);
    }

    private static void Foreground(nint hwnd)
    {
        nint fg = SyncInterop.GetForegroundWindow();
        uint tidFg = WindowInterop.GetWindowThreadProcessId(fg, out _);
        uint tidMe = SyncInterop.GetCurrentThreadId();
        LoginInterop.AttachThreadInput(tidMe, tidFg, true);
        WindowInterop.ShowWindow(hwnd, LoginInterop.SW_RESTORE);
        LoginInterop.SetForegroundWindow(hwnd);
        LoginInterop.BringWindowToTop(hwnd);
        LoginInterop.AttachThreadInput(tidMe, tidFg, false);
    }

    public static (int X, int Y) ClickFraction(nint hwnd, double fx, double fy)
    {
        var (sx, sy, w, h) = ClientRectScreen(hwnd);
        int x = sx + (int)Math.Round(fx * w);
        int y = sy + (int)Math.Round(fy * h);
        Foreground(hwnd);
        Thread.Sleep(300);
        LoginInterop.SetCursorPos(x, y);
        Thread.Sleep(150);
        LoginInterop.mouse_event(LoginInterop.MOUSEEVENTF_LEFTDOWN, 0, 0, 0, 0);
        Thread.Sleep(60);
        LoginInterop.mouse_event(LoginInterop.MOUSEEVENTF_LEFTUP, 0, 0, 0, 0);
        return (x, y);
    }
}
