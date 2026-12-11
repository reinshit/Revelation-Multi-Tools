using RevelationMultiSync.Core.Models;

namespace RevelationMultiSync.Core.Services;

/// <summary>Phase 4 — per-instance performance control (port of autosync/lightweight.py):
/// inject litebox.dll, drive it through its control file, hide windows, suspend processes.</summary>
public interface IPerfController
{
    /// <summary>Load litebox.dll into the game process. Throws <see cref="InjectionException"/>.</summary>
    void InjectLitebox(int pid);

    /// <summary>Write the control file litebox.dll (in <paramref name="pid"/>) polls every 500 ms.</summary>
    void WriteControl(int pid, LiteControl control);

    void RemoveControl(int pid);

    void HideWindow(nint hwnd);
    void ShowWindow(nint hwnd);

    bool Suspend(int pid);
    bool Resume(int pid);

    /// <summary>Trim the process working set (EmptyWorkingSet) — reclaims physical RAM.</summary>
    bool TrimWorkingSet(int pid);

    /// <summary>Hard-cap the working set at <paramref name="maxMb"/> MB without suspending —
    /// physical RAM can't exceed it (Windows pages out the rest).</summary>
    bool LockWorkingSet(int pid, int maxMb);

    /// <summary>Remove the hard working-set cap — back to system-managed.</summary>
    bool UnlockWorkingSet(int pid);
}
