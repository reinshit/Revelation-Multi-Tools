using System.Runtime.InteropServices;

namespace RevelationMultiSync.Core.Interop;

// TRACK Phase 3 — P/Invoke + constants/structs for the LL hooks, message loop, and
// the mapping/dispatch math. Ported from autosync/win32.py (sync-specific parts),
// sync.py, mapping.py. Reuses WindowInterop.RECT / WindowInterop.POINT (track 1a).
internal static class SyncInterop
{
    // --- window messages ---
    internal const uint WM_QUIT = 0x0012;
    internal const uint WM_KEYDOWN = 0x0100, WM_KEYUP = 0x0101, WM_CHAR = 0x0102;
    internal const uint WM_SYSKEYDOWN = 0x0104, WM_SYSKEYUP = 0x0105;
    internal const uint WM_MOUSEMOVE = 0x0200;
    internal const uint WM_LBUTTONDOWN = 0x0201, WM_LBUTTONUP = 0x0202;
    internal const uint WM_RBUTTONDOWN = 0x0204, WM_RBUTTONUP = 0x0205;
    internal const uint WM_MBUTTONDOWN = 0x0207, WM_MBUTTONUP = 0x0208;
    internal const uint WM_MOUSEWHEEL = 0x020A;

    internal static readonly HashSet<uint> MouseMessages = new()
    {
        WM_MOUSEMOVE, WM_LBUTTONDOWN, WM_LBUTTONUP, WM_RBUTTONDOWN,
        WM_RBUTTONUP, WM_MBUTTONDOWN, WM_MBUTTONUP, WM_MOUSEWHEEL,
    };

    // --- MK_* mouse key flags ---
    internal const uint MK_LBUTTON = 0x0001, MK_RBUTTON = 0x0002, MK_SHIFT = 0x0004;
    internal const uint MK_CONTROL = 0x0008, MK_MBUTTON = 0x0010;

    // --- virtual keys ---
    internal const int VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_MENU = 0x12;

    // --- hooks ---
    internal const int WH_KEYBOARD_LL = 13, WH_MOUSE_LL = 14, HC_ACTION = 0;
    internal const uint LLKHF_EXTENDED = 0x01, LLKHF_INJECTED = 0x10, LLKHF_ALTDOWN = 0x20;
    internal const uint LLMHF_INJECTED = 0x01;

    // --- window tree / ancestors ---
    internal const uint GA_PARENT = 1, GA_ROOT = 2;
    internal const uint GW_HWNDNEXT = 2, GW_CHILD = 5;
    internal const uint CWP_SKIPINVISIBLE = 0x0001, CWP_SKIPTRANSPARENT = 0x0004;
    internal const uint CWP_FLAGS = CWP_SKIPINVISIBLE | CWP_SKIPTRANSPARENT;

    internal const int ERROR_ACCESS_DENIED = 5;

    internal delegate nint HookProc(int nCode, nint wParam, nint lParam);

    [StructLayout(LayoutKind.Sequential)]
    internal struct MSG
    {
        public nint hwnd;
        public uint message;
        public nint wParam;
        public nint lParam;
        public uint time;
        public WindowInterop.POINT pt;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MSLLHOOKSTRUCT
    {
        public WindowInterop.POINT pt;
        public uint mouseData;
        public uint flags;
        public uint time;
        public nuint dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct KBDLLHOOKSTRUCT
    {
        public uint vkCode;
        public uint scanCode;
        public uint flags;
        public uint time;
        public nuint dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct GUITHREADINFO
    {
        public uint cbSize;
        public uint flags;
        public nint hwndActive;
        public nint hwndFocus;
        public nint hwndCapture;
        public nint hwndMenuOwner;
        public nint hwndMoveSize;
        public nint hwndCaret;
        public WindowInterop.RECT rcCaret;
    }

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern nint SetWindowsHookExW(int idHook, HookProc lpfn, nint hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool UnhookWindowsHookEx(nint hhk);

    [DllImport("user32.dll")]
    internal static extern nint CallNextHookEx(nint hhk, int nCode, nint wParam, nint lParam);

    [DllImport("user32.dll")]
    internal static extern int GetMessageW(out MSG lpMsg, nint hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [DllImport("user32.dll")]
    internal static extern bool TranslateMessage(ref MSG lpMsg);

    [DllImport("user32.dll")]
    internal static extern nint DispatchMessageW(ref MSG lpMsg);

    [DllImport("user32.dll")]
    internal static extern bool PostThreadMessageW(uint idThread, uint Msg, nint wParam, nint lParam);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool PostMessageW(nint hWnd, uint Msg, nint wParam, nint lParam);

    [DllImport("user32.dll")]
    internal static extern bool GetGUIThreadInfo(uint idThread, ref GUITHREADINFO lpgui);

    [DllImport("user32.dll")]
    internal static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll")]
    internal static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    internal static extern nint GetAncestor(nint hwnd, uint gaFlags);

    [DllImport("user32.dll")]
    internal static extern nint ChildWindowFromPointEx(nint hWndParent, WindowInterop.POINT pt, uint uFlags);

    [DllImport("user32.dll")]
    internal static extern bool ScreenToClient(nint hWnd, ref WindowInterop.POINT lpPoint);

    [DllImport("user32.dll")]
    internal static extern bool IsChild(nint hWndParent, nint hWnd);

    [DllImport("user32.dll")]
    internal static extern bool PhysicalToLogicalPointForPerMonitorDPI(nint hWnd, ref WindowInterop.POINT lpPoint);

    [DllImport("kernel32.dll")]
    internal static extern uint GetCurrentThreadId();

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    internal static extern nint GetModuleHandleW(string? lpModuleName);
}
