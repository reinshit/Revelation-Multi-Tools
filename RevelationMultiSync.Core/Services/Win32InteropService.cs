using RevelationMultiSync.Core.Models;

namespace RevelationMultiSync.Core.Services;

// TRACK 1a — implement against the Python autosync/win32.py + windows.py + layout.py.
// Put P/Invoke in a sibling WindowInterop.cs (user32: EnumWindows, GetWindowThreadProcessId,
// QueryFullProcessImageNameW, GetWindowRect/GetClientRect/ClientToScreen, SetWindowPos,
// ShowWindow, SetWindowTextW; shell32 IsUserAnAdmin; per-monitor-v2 DPI).
public sealed class Win32InteropService : IWin32InteropService
{
    public IReadOnlyList<GameWindow> FindGameWindows(
        bool includeAll = false, string titleFilter = "", IEnumerable<string>? extraProcesses = null)
        => throw new NotImplementedException();

    public (int X, int Y, int Width, int Height) WindowRect(nint hwnd) => throw new NotImplementedException();
    public (int X, int Y, int Width, int Height) ClientRectScreen(nint hwnd) => throw new NotImplementedException();
    public void ShowWindow(nint hwnd, bool show) => throw new NotImplementedException();
    public int Arrange(IReadOnlyList<GameWindow> windows,
        int columns, int left, int top, int width = 0, int height = 0, int gap = 0)
        => throw new NotImplementedException();
    public void SetCaption(nint hwnd, string title) => throw new NotImplementedException();
    public bool IsAdmin() => throw new NotImplementedException();
    public void SetDpiAware() => throw new NotImplementedException();
}
