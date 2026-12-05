namespace RevelationMultiSync.Core.Services;

// TRACK 1b — port of autosync/ipc.py.
// Pipe: \\.\pipe\autosync_<pid> (the DLL creates it; open GENERIC_WRITE with a connect-retry loop).
// Cmd = [StructLayout(Sequential, Pack=1)] { uint Type; uint Msg; int X; int Y; uint Flags;
//        int Wheel; uint Vk; uint Scan; ulong Hwnd; }  (40 bytes, Python "<IIiiIiIIQ").
// Type: 1=mouse, 2=key, 3=config(send Hwnd first), 4=clear. Coords = target client px.
public sealed class PipeClient : IPipeClient
{
    private readonly int _pid;

    public PipeClient(int pid) => _pid = pid;

    public bool Connected => throw new NotImplementedException();
    public bool Connect() => throw new NotImplementedException();
    public void Configure(nint hwnd) => throw new NotImplementedException();
    public void SendMouse(uint msg, int x, int y, uint flags, int wheel) => throw new NotImplementedException();
    public void SendKey(uint msg, uint vk, uint scan) => throw new NotImplementedException();
    public void Clear() => throw new NotImplementedException();

    public void Dispose() { }
}
