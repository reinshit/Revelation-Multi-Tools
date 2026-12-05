using RevelationMultiSync.Core.Interop;
using RevelationMultiSync.Core.Models;

namespace RevelationMultiSync.Core.Services;

// Phase 6 — port of autosync/windows.py CaptionRenamer. Rename window captions
// ({n} = position, {title} = original) and restore them.
public sealed class CaptionRenamer
{
    private readonly IWin32InteropService _win32;
    private readonly Dictionary<nint, string> _original = new();

    public CaptionRenamer(IWin32InteropService win32) => _win32 = win32;

    public void Rename(IReadOnlyList<GameWindow> windows, string pattern)
    {
        for (int i = 0; i < windows.Count; i++)
        {
            GameWindow w = windows[i];
            if (!WindowInterop.IsWindow(w.Hwnd))
                continue;
            if (!_original.ContainsKey(w.Hwnd))
                _original[w.Hwnd] = w.Title;
            string title = (pattern ?? "Window {n}")
                .Replace("{n}", (i + 1).ToString())
                .Replace("{title}", _original[w.Hwnd]);
            _win32.SetCaption(w.Hwnd, title);
        }
    }

    public int Restore()
    {
        int restored = 0;
        foreach (var (hwnd, title) in _original)
        {
            if (WindowInterop.IsWindow(hwnd))
            {
                _win32.SetCaption(hwnd, title);
                restored++;
            }
        }
        _original.Clear();
        return restored;
    }
}
