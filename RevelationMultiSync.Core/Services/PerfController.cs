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
            $"farclip={c.FarClip}\n";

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

    public bool Suspend(int pid) => WithHandle(pid, h => PerfInterop.NtSuspendProcess(h) == 0);
    public bool Resume(int pid) => WithHandle(pid, h => PerfInterop.NtResumeProcess(h) == 0);

    private static bool WithHandle(int pid, Func<nint, bool> action)
    {
        nint h = PerfInterop.OpenProcess(PerfInterop.PROCESS_SUSPEND_RESUME, false, (uint)pid);
        if (h == 0) return false;
        try { return action(h); }
        finally { PerfInterop.CloseHandle(h); }
    }
}
