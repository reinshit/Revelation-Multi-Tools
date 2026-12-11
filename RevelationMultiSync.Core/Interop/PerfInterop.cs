using System.Runtime.InteropServices;

namespace RevelationMultiSync.Core.Interop;

// Phase 4 — process suspend/resume (port of autosync/lightweight.py's NtSuspendProcess path).
internal static class PerfInterop
{
    internal const uint PROCESS_SUSPEND_RESUME = 0x0800;
    internal const uint PROCESS_QUERY_INFORMATION = 0x0400;
    internal const uint PROCESS_SET_QUOTA = 0x0100;

    [DllImport("ntdll.dll")]
    internal static extern int NtSuspendProcess(nint hProcess);

    [DllImport("ntdll.dll")]
    internal static extern int NtResumeProcess(nint hProcess);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern nint OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool CloseHandle(nint hObject);

    // Trims a process's working set: Windows reclaims its physical pages (RSS drops;
    // pages move to standby/pagefile). Best paired with Suspend for idle multi-box instances.
    [DllImport("psapi.dll", SetLastError = true)]
    internal static extern bool EmptyWorkingSet(nint hProcess);
}
