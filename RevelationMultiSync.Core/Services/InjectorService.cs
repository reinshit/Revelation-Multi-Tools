using System.Runtime.InteropServices;
using System.Text;
using RevelationMultiSync.Core.Interop;

namespace RevelationMultiSync.Core.Services;

// TRACK 1b — port of autosync/injector.py.
public sealed class InjectorService : IInjectorService
{
    public void Inject(int pid, string dllPath)
    {
        string full = Path.GetFullPath(dllPath);
        if (!File.Exists(full))
            throw new InjectionException($"DLL not found: {full}");

        byte[] pathBytes = Encoding.Unicode.GetBytes(full + "\0");

        nint process = InjectionInterop.OpenProcess(InjectionInterop.INJECT_RIGHTS, false, (uint)pid);
        if (process == 0)
            throw new InjectionException(
                $"OpenProcess failed for pid {pid} (error {Marshal.GetLastWin32Error()}). " +
                "If the game runs as Administrator, run this app as Administrator too.");

        nint remote = 0;
        try
        {
            nint kernel32 = InjectionInterop.GetModuleHandleW("kernel32.dll");
            nint loadLibrary = InjectionInterop.GetProcAddress(kernel32, "LoadLibraryW");
            if (loadLibrary == 0)
                throw new InjectionException("Could not resolve LoadLibraryW.");

            remote = InjectionInterop.VirtualAllocEx(
                process, 0, (nuint)pathBytes.Length, InjectionInterop.MEM_COMMIT_RESERVE, InjectionInterop.PAGE_READWRITE);
            if (remote == 0)
                throw new InjectionException($"VirtualAllocEx failed (error {Marshal.GetLastWin32Error()}).");

            if (!InjectionInterop.WriteProcessMemory(process, remote, pathBytes, (nuint)pathBytes.Length, out _))
                throw new InjectionException($"WriteProcessMemory failed (error {Marshal.GetLastWin32Error()}).");

            nint thread = InjectionInterop.CreateRemoteThread(process, 0, 0, loadLibrary, remote, 0, 0);
            if (thread == 0)
                throw new InjectionException($"CreateRemoteThread failed (error {Marshal.GetLastWin32Error()}).");

            try
            {
                InjectionInterop.WaitForSingleObject(thread, 10000);
                InjectionInterop.GetExitCodeThread(thread, out uint exitCode);
                if (exitCode == 0)
                    throw new InjectionException("LoadLibraryW in the target process returned 0 (DLL failed to load).");
            }
            finally
            {
                InjectionInterop.CloseHandle(thread);
            }
        }
        finally
        {
            if (remote != 0)
                InjectionInterop.VirtualFreeEx(process, remote, 0, InjectionInterop.MEM_RELEASE);
            InjectionInterop.CloseHandle(process);
        }
    }
}
