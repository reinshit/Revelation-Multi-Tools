using System.Runtime.InteropServices;

namespace RevelationMultiSync.Core.Interop;

// Phase 6 — DWM live thumbnails (port of autosync/thumbs.py) hosted in a raw Win32 window.
// DWM draws each source window live onto a destination rect of the host window; using a raw
// window (not the WinUI composition surface) avoids the XAML "airspace" problem entirely.
internal static class DwmInterop
{
    internal delegate nint WndProc(nint hWnd, uint msg, nint wParam, nint lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct WNDCLASSEXW
    {
        public uint cbSize;
        public uint style;
        public nint lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public nint hInstance;
        public nint hIcon;
        public nint hCursor;
        public nint hbrBackground;
        [MarshalAs(UnmanagedType.LPWStr)] public string? lpszMenuName;
        [MarshalAs(UnmanagedType.LPWStr)] public string lpszClassName;
        public nint hIconSm;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct DWM_THUMBNAIL_PROPERTIES
    {
        public uint dwFlags;
        public WindowInterop.RECT rcDestination;
        public WindowInterop.RECT rcSource;
        public byte opacity;
        public int fVisible;              // BOOL
        public int fSourceClientAreaOnly; // BOOL
    }

    internal const uint DWM_TNP_RECTDESTINATION = 0x00000001;
    internal const uint DWM_TNP_OPACITY = 0x00000004;
    internal const uint DWM_TNP_VISIBLE = 0x00000008;
    internal const uint DWM_TNP_SOURCECLIENTAREAONLY = 0x00000010;

    internal const uint WS_OVERLAPPEDWINDOW = 0x00CF0000;
    internal const int CW_USEDEFAULT = unchecked((int)0x80000000);
    internal const int SW_SHOW = 5;

    internal const uint WM_SIZE = 0x0005;
    internal const uint WM_CLOSE = 0x0010;
    internal const uint WM_DESTROY = 0x0002;

    internal const int BLACK_BRUSH = 4;
    internal const int IDC_ARROW = 32512;

    [DllImport("dwmapi.dll")]
    internal static extern int DwmRegisterThumbnail(nint dest, nint src, out nint thumbId);

    [DllImport("dwmapi.dll")]
    internal static extern int DwmUnregisterThumbnail(nint thumbId);

    [DllImport("dwmapi.dll")]
    internal static extern int DwmUpdateThumbnailProperties(nint hThumbnailId, ref DWM_THUMBNAIL_PROPERTIES ptnProperties);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    internal static extern ushort RegisterClassExW(ref WNDCLASSEXW lpwcx);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    internal static extern nint CreateWindowExW(uint dwExStyle, string lpClassName, string lpWindowName,
        uint dwStyle, int x, int y, int nWidth, int nHeight, nint hWndParent, nint hMenu, nint hInstance, nint lpParam);

    [DllImport("user32.dll")]
    internal static extern nint DefWindowProcW(nint hWnd, uint msg, nint wParam, nint lParam);

    [DllImport("user32.dll")]
    internal static extern bool DestroyWindow(nint hWnd);

    [DllImport("user32.dll")]
    internal static extern bool ShowWindow(nint hWnd, int nCmdShow);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    internal static extern nint LoadCursorW(nint hInstance, nint lpCursorName);

    [DllImport("gdi32.dll")]
    internal static extern nint GetStockObject(int i);
}
