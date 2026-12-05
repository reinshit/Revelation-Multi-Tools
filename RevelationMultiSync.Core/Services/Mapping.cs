using System.Runtime.InteropServices;
using System.Text;
using RevelationMultiSync.Core.Interop;
using RevelationMultiSync.Core.Models;

namespace RevelationMultiSync.Core.Services;

// Phase 3 — port of autosync/mapping.py. Translates master-window input into window
// messages for other windows: a screen point on the master becomes a fraction of the
// child window it lands on, replayed at the same spot in every other window's child tree.
internal readonly record struct Target(nint Hwnd, int X, int Y, int Sx, int Sy);

internal static class Mapping
{
    // --- child window tree helpers ---
    internal static List<nint> Children(nint hwnd)
    {
        var result = new List<nint>();
        nint child = WindowInterop.GetWindow(hwnd, SyncInterop.GW_CHILD);
        while (child != 0)
        {
            result.Add(child);
            child = WindowInterop.GetWindow(child, SyncInterop.GW_HWNDNEXT);
        }
        return result;
    }

    internal static nint DeepestChildAt(nint top, int x, int y)
    {
        nint current = top;
        for (int i = 0; i < 32; i++)
        {
            var pt = new WindowInterop.POINT { X = x, Y = y };
            SyncInterop.ScreenToClient(current, ref pt);
            nint child = SyncInterop.ChildWindowFromPointEx(current, pt, SyncInterop.CWP_FLAGS);
            if (child == 0 || child == current)
                return current;
            current = child;
        }
        return current;
    }

    internal static List<PathStep> ChildPath(nint top, nint child)
    {
        var path = new List<PathStep>();
        nint current = child;
        for (int i = 0; i < 32; i++)
        {
            if (current == top || current == 0)
                break;
            nint parent = SyncInterop.GetAncestor(current, SyncInterop.GA_PARENT);
            if (parent == 0)
                break;
            string cls = ClassNameOf(current);
            var same = Children(parent).Where(h => ClassNameOf(h) == cls).ToList();
            int index = same.IndexOf(current);
            if (index < 0) index = 0;
            path.Add(new PathStep(cls, index));
            current = parent;
        }
        path.Reverse();
        return path;
    }

    internal static nint ResolvePath(nint top, IReadOnlyList<PathStep> path)
    {
        nint current = top;
        foreach (var step in path)
        {
            var same = Children(current).Where(h => ClassNameOf(h) == step.Cls).ToList();
            if (step.Index >= same.Count)
                return 0;
            current = same[step.Index];
        }
        return current;
    }

    internal static int Scale(double frac, int size)
    {
        if (size <= 0) return 0;
        int px = (int)Math.Round(frac * size);
        return Math.Max(0, Math.Min(size - 1, px));
    }

    private static double Fraction(int value, int origin, int size)
        => size > 0 ? (double)(value - origin) / size : 0.0;

    // --- geometry helpers ---
    internal static (int X, int Y, int W, int H) ClientRectScreen(nint hwnd)
    {
        WindowInterop.GetClientRect(hwnd, out WindowInterop.RECT r);
        var origin = new WindowInterop.POINT { X = 0, Y = 0 };
        WindowInterop.ClientToScreen(hwnd, ref origin);
        return (origin.X, origin.Y, r.Right - r.Left, r.Bottom - r.Top);
    }

    internal static string ClassNameOf(nint hwnd)
    {
        var sb = new StringBuilder(256);
        WindowInterop.GetClassNameW(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    private static (int X, int Y) ToLogical(nint hwnd, int x, int y)
    {
        var pt = new WindowInterop.POINT { X = x, Y = y };
        SyncInterop.PhysicalToLogicalPointForPerMonitorDPI(hwnd, ref pt);
        return (pt.X, pt.Y);
    }

    internal static int MakeLparam(int x, int y) => ((y & 0xFFFF) << 16) | (x & 0xFFFF);

    // --- master capture -> InputEvent ---
    internal static InputEvent NormalizeMouse(nint master, int x, int y, uint msg, uint mk = 0, int wheel = 0)
    {
        nint child = DeepestChildAt(master, x, y);
        var (cx, cy, cw, ch) = ClientRectScreen(child);
        var (tx, ty, tw, th) = ClientRectScreen(master);
        return new InputEvent
        {
            Kind = "mouse",
            Msg = msg,
            Path = ChildPath(master, child),
            Fx = Fraction(x, cx, cw),
            Fy = Fraction(y, cy, ch),
            Tfx = Fraction(x, tx, tw),
            Tfy = Fraction(y, ty, th),
            Mk = mk,
            Wheel = wheel,
        };
    }

    internal static nint ThreadFocus(nint top)
    {
        if (top == 0) return 0;
        uint tid = WindowInterop.GetWindowThreadProcessId(top, out _);
        var info = new SyncInterop.GUITHREADINFO { cbSize = (uint)Marshal.SizeOf<SyncInterop.GUITHREADINFO>() };
        return SyncInterop.GetGUIThreadInfo(tid, ref info) ? info.hwndFocus : 0;
    }

    internal static InputEvent NormalizeKey(nint master, uint msg, uint vk, uint scan, uint flags)
    {
        nint focus = master != 0 ? ThreadFocus(master) : 0;
        var path = (focus != 0 && focus != master && SyncInterop.IsChild(master, focus))
            ? ChildPath(master, focus)
            : new List<PathStep>();
        return new InputEvent
        {
            Kind = "key",
            Msg = msg,
            Path = path,
            Vk = vk,
            Scan = scan,
            Ext = (flags & SyncInterop.LLKHF_EXTENDED) != 0,
            Alt = (flags & SyncInterop.LLKHF_ALTDOWN) != 0,
        };
    }

    // --- InputEvent -> window message on a target ---
    internal static Target Locate(nint top, InputEvent ev)
    {
        nint child = ev.Path.Count > 0 ? ResolvePath(top, ev.Path) : top;
        int sx, sy, cx, cy;
        if (child != 0)
        {
            var (ccx, ccy, cw, ch) = ClientRectScreen(child);
            cx = ccx; cy = ccy;
            sx = ccx + Scale(ev.Fx, cw);
            sy = ccy + Scale(ev.Fy, ch);
        }
        else
        {
            var (tx, ty, tw, th) = ClientRectScreen(top);
            sx = tx + Scale(ev.Tfx, tw);
            sy = ty + Scale(ev.Tfy, th);
            child = DeepestChildAt(top, sx, sy);
            var (ccx, ccy, _, _) = ClientRectScreen(child);
            cx = ccx; cy = ccy;
        }
        var (lx, ly) = ToLogical(child, sx, sy);
        var (ox, oy) = ToLogical(child, cx, cy);
        return new Target(child, lx - ox, ly - oy, lx, ly);
    }

    internal static nint KeyboardTarget(nint top)
    {
        nint focus = ThreadFocus(top);
        if (focus != 0 && focus != top && SyncInterop.IsChild(top, focus))
            return focus;
        nint best = top;
        long bestArea = 0;
        foreach (nint child in Children(top))
        {
            if (!WindowInterop.IsWindowVisible(child))
                continue;
            var (_, _, w, h) = ClientRectScreen(child);
            long area = (long)w * h;
            if (area > bestArea)
            {
                best = child;
                bestArea = area;
            }
        }
        return best;
    }

    internal static int KeyLparam(InputEvent ev)
    {
        bool up = ev.Msg is SyncInterop.WM_KEYUP or SyncInterop.WM_SYSKEYUP;
        uint value = 1u | ((ev.Scan & 0xFF) << 16);
        if (ev.Ext) value |= 1u << 24;
        if (ev.Alt) value |= 1u << 29;
        if (up) value |= (1u << 30) | (1u << 31);
        return unchecked((int)value);
    }

    internal static int Dispatch(InputEvent ev, nint top)
    {
        if (!WindowInterop.IsWindow(top))
            return -1;

        bool ok;
        if (ev.Kind == "mouse")
        {
            Target target = Locate(top, ev);
            nint wparam, lparam;
            if (ev.Msg == SyncInterop.WM_MOUSEWHEEL)
            {
                int hi = (ev.Wheel & 0xFFFF) << 16;
                int lo = (int)(ev.Mk & 0xFFFF);
                wparam = (nint)(uint)(hi | lo);
                lparam = (nint)(uint)MakeLparam(target.Sx, target.Sy);
            }
            else
            {
                wparam = (nint)ev.Mk;
                lparam = (nint)(uint)MakeLparam(target.X, target.Y);
            }
            ok = SyncInterop.PostMessageW(target.Hwnd, ev.Msg, wparam, lparam);
        }
        else
        {
            nint target = ev.Path.Count > 0 ? ResolvePath(top, ev.Path) : 0;
            if (target == 0)
                target = KeyboardTarget(top);
            ok = SyncInterop.PostMessageW(target, ev.Msg, (nint)ev.Vk, (nint)(uint)KeyLparam(ev));
        }
        return ok ? 0 : Marshal.GetLastWin32Error();
    }
}
