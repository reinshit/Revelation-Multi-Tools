namespace RevelationMultiSync.Core.Services;

// TRACK 1b — port of autosync/injector.py.
// OpenProcess(PROCESS_CREATE_THREAD|QUERY_INFORMATION|VM_OPERATION|VM_WRITE|VM_READ) ->
// VirtualAllocEx -> WriteProcessMemory(dll path, UTF-16) ->
// CreateRemoteThread(LoadLibraryW addr from GetProcAddress(GetModuleHandle("kernel32"),"LoadLibraryW")).
// MUST be x64. Exit code 0 from the remote thread => load failed. Needs elevation when the game is elevated.
public sealed class InjectorService : IInjectorService
{
    public void Inject(int pid, string dllPath) => throw new NotImplementedException();
}
