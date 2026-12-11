using System.Globalization;
using RevelationMultiSync.Core.Interop;
using RevelationMultiSync.Core.Models;

namespace RevelationMultiSync.Core.Services;

// Phase 4 — port of autosync/lightweight.py. The control-file format MUST match lite_mod/litebox.c
// exactly: key=value lines render/lite/fps/resscale/farclip, polled every 500 ms.
public sealed class PerfController : IPerfController
{
    private readonly IInjectorService _injector;
    private readonly IWin32InteropService _win32;
    private readonly string _liteboxDll;

    public PerfController(IInjectorService injector, IWin32InteropService win32, string liteboxDllPath)
    {
        _injector = injector;
        _win32 = win32;
        _liteboxDll = liteboxDllPath;
    }

    public void InjectLitebox(int pid) => _injector.Inject(pid, _liteboxDll);

    private static string ControlPath(int pid)
        => Path.Combine(Path.GetTempPath(), $"revlite_{pid}.txt");

    public void WriteControl(int pid, LiteControl c)
    {
        string text =
            $"render={(c.Render ? 1 : 0)}\n" +
            $"lite={(c.Lite ? 1 : 0)}\n" +
            $"fps={c.Fps}\n" +
            $"resscale={c.ResScale.ToString("0.00", CultureInfo.InvariantCulture)}\n" +
            $"farclip={c.FarClip}\n" +
            $"texbudget={c.TexBudget}\n";

        string path = ControlPath(pid);
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, text);
        File.Move(tmp, path, overwrite: true);  // atomic replace so the DLL never reads a half-written file
    }

    public void RemoveControl(int pid)
    {
        try { File.Delete(ControlPath(pid)); }
        catch { /* ignore */ }
    }

    public void HideWindow(nint hwnd) => _win32.ShowWindow(hwnd, false);
    public void ShowWindow(nint hwnd) => _win32.ShowWindow(hwnd, true);

    public bool Suspend(int pid) => WithHandle(pid, PerfInterop.PROCESS_SUSPEND_RESUME, h => PerfInterop.NtSuspendProcess(h) == 0);
    public bool Resume(int pid) => WithHandle(pid, PerfInterop.PROCESS_SUSPEND_RESUME, h => PerfInterop.NtResumeProcess(h) == 0);

    // EmptyWorkingSet reclaims the process's physical RAM. Needs QUERY_INFORMATION | SET_QUOTA.
    public bool TrimWorkingSet(int pid)
        => WithHandle(pid, PerfInterop.PROCESS_QUERY_INFORMATION | PerfInterop.PROCESS_SET_QUOTA,
                      PerfInterop.EmptyWorkingSet);

    // Hard-cap physical RAM at maxMb without suspending — the process keeps running, Windows
    // pages out the excess. Great for idle/background boxes; too tight on an active box = paging.
    public bool LockWorkingSet(int pid, int maxMb)
    {
        if (maxMb < 64) maxMb = 64;
        long maxBytes = (long)maxMb * 1024 * 1024;
        nint max = (nint)maxBytes;
        nint min = (nint)Math.Min(maxBytes, 48L * 1024 * 1024);   // 48 MB floor
        return WithHandle(pid, PerfInterop.PROCESS_QUERY_INFORMATION | PerfInterop.PROCESS_SET_QUOTA,
            h => PerfInterop.SetProcessWorkingSetSizeEx(h, min, max,
                     PerfInterop.QUOTA_LIMITS_HARDWS_MAX_ENABLE | PerfInterop.QUOTA_LIMITS_HARDWS_MIN_DISABLE));
    }

    // Remove the hard cap: (-1,-1,0) resets to system-managed (dynamic) working set.
    public bool UnlockWorkingSet(int pid)
        => WithHandle(pid, PerfInterop.PROCESS_QUERY_INFORMATION | PerfInterop.PROCESS_SET_QUOTA,
            h => PerfInterop.SetProcessWorkingSetSizeEx(h, (nint)(-1), (nint)(-1), 0));

    private static bool WithHandle(int pid, uint access, Func<nint, bool> action)
    {
        nint h = PerfInterop.OpenProcess(access, false, (uint)pid);
        if (h == 0) return false;
        try { return action(h); }
        finally { PerfInterop.CloseHandle(h); }
    }
}
