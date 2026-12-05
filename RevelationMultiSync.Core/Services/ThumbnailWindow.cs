using System.Runtime.InteropServices;
using RevelationMultiSync.Core.Interop;

namespace RevelationMultiSync.Core.Services;

/// <summary>Phase 6 — a floating window that shows live DWM thumbnails of the given source
/// windows tiled in a grid (port of autosync/thumbs.py). Live (DWM updates automatically),
/// so it shows a DirectX game's real frames, which a screenshot/PrintWindow grid cannot.
/// Create on the UI thread (it needs that thread's message pump). One window at a time.</summary>
public sealed class ThumbnailWindow
{
    private const string ClassName = "RevMultiSyncThumbHost";

    private static ThumbnailWindow? _current;
    private static bool _classRegistered;
    private static DwmInterop.WndProc? _wndProcKeepAlive;  // must outlive the window

    private readonly List<nint> _sources;
    private readonly List<nint> _thumbs = new();
    private nint _hwnd;

    // diagnostics
    public nint Hwnd => _hwnd;
    public uint CreateError { get; private set; }
    public static ushort ClassAtom { get; private set; }
    public static uint ClassError { get; private set; }
    public int RegisteredThumbs => _thumbs.Count;

    public ThumbnailWindow(IReadOnlyList<nint> sources) => _sources = sources.ToList();

    public void Show()
    {
        if (_sources.Count == 0) return;

        // Only one host window at a time — close any previous one.
        if (_current is { _hwnd: not 0 })
            DwmInterop.DestroyWindow(_current._hwnd);
        _current = this;

        EnsureClassRegistered();
        nint hInst = SyncInterop.GetModuleHandleW(null);
        _hwnd = DwmInterop.CreateWindowExW(
            0, ClassName, "Thumbnails - Revelation Multi Tools",
            DwmInterop.WS_OVERLAPPEDWINDOW,
            DwmInterop.CW_USEDEFAULT, DwmInterop.CW_USEDEFAULT, 920, 620,
            0, 0, hInst, 0);
        CreateError = (uint)Marshal.GetLastWin32Error();
        if (_hwnd == 0) { _current = null; return; }

        foreach (nint src in _sources)
        {
            if (DwmInterop.DwmRegisterThumbnail(_hwnd, src, out nint thumb) == 0 && thumb != 0)
                _thumbs.Add(thumb);
        }

        DwmInterop.ShowWindow(_hwnd, DwmInterop.SW_SHOW);
        Layout();
    }

    private void Layout()
    {
        if (_hwnd == 0 || _thumbs.Count == 0) return;
        WindowInterop.GetClientRect(_hwnd, out WindowInterop.RECT rc);
        int w = rc.Right - rc.Left, h = rc.Bottom - rc.Top;
        if (w <= 0 || h <= 0) return;

        int n = _thumbs.Count;
        int cols = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(n)));
        int rows = Math.Max(1, (int)Math.Ceiling((double)n / cols));
        int cw = w / cols, ch = h / rows;
        const int pad = 6;

        for (int i = 0; i < n; i++)
        {
            int cx = (i % cols) * cw;
            int cy = (i / cols) * ch;
            var dest = new WindowInterop.RECT
            {
                Left = cx + pad, Top = cy + pad,
                Right = cx + cw - pad, Bottom = cy + ch - pad,
            };
            var props = new DwmInterop.DWM_THUMBNAIL_PROPERTIES
            {
                dwFlags = DwmInterop.DWM_TNP_RECTDESTINATION | DwmInterop.DWM_TNP_VISIBLE
                        | DwmInterop.DWM_TNP_SOURCECLIENTAREAONLY,
                rcDestination = dest,
                fVisible = 1,
                fSourceClientAreaOnly = 1,
            };
            DwmInterop.DwmUpdateThumbnailProperties(_thumbs[i], ref props);
        }
    }

    private void Cleanup()
    {
        foreach (nint t in _thumbs)
            DwmInterop.DwmUnregisterThumbnail(t);
        _thumbs.Clear();
        _hwnd = 0;
    }

    private static void EnsureClassRegistered()
    {
        if (_classRegistered) return;
        _wndProcKeepAlive = StaticWndProc;
        var wc = new DwmInterop.WNDCLASSEXW
        {
            cbSize = (uint)Marshal.SizeOf<DwmInterop.WNDCLASSEXW>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProcKeepAlive),
            hInstance = SyncInterop.GetModuleHandleW(null),
            hCursor = DwmInterop.LoadCursorW(0, DwmInterop.IDC_ARROW),
            hbrBackground = DwmInterop.GetStockObject(DwmInterop.BLACK_BRUSH),
            lpszClassName = ClassName,
        };
        ClassAtom = DwmInterop.RegisterClassExW(ref wc);
        ClassError = ClassAtom == 0 ? (uint)Marshal.GetLastWin32Error() : 0;
        _classRegistered = true;
    }

    private static nint StaticWndProc(nint hwnd, uint msg, nint wParam, nint lParam)
    {
        ThumbnailWindow? self = _current;
        if (self is not null && hwnd == self._hwnd)
        {
            switch (msg)
            {
                case DwmInterop.WM_SIZE:
                    self.Layout();
                    break;
                case DwmInterop.WM_CLOSE:
                    DwmInterop.DestroyWindow(hwnd);
                    return 0;
                case DwmInterop.WM_DESTROY:
                    self.Cleanup();
                    if (_current == self) _current = null;
                    return 0;
            }
        }
        return DwmInterop.DefWindowProcW(hwnd, msg, wParam, lParam);
    }
}
