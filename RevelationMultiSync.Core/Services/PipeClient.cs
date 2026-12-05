using System.Buffers.Binary;
using RevelationMultiSync.Core.Interop;

namespace RevelationMultiSync.Core.Services;

// TRACK 1b — port of autosync/ipc.py.
// Cmd layout (little-endian, 40 bytes, Python "<IIiiIiIIQ"):
//   uint Type; uint Msg; int X; int Y; uint Flags; int Wheel; uint Vk; uint Scan; ulong Hwnd
public sealed class PipeClient : IPipeClient
{
    private const uint CMD_MOUSE = 1, CMD_KEY = 2, CMD_CONFIG = 3, CMD_CLEAR = 4;

    private readonly string _name;
    private nint _handle;   // 0 = not connected

    public PipeClient(int pid) => _name = $@"\\.\pipe\autosync_{pid}";

    public bool Connected => _handle != 0 && _handle != InjectionInterop.INVALID_HANDLE_VALUE;

    public bool Connect()
    {
        for (int attempt = 0; attempt < 20; attempt++)
        {
            nint h = InjectionInterop.CreateFileW(
                _name, InjectionInterop.GENERIC_WRITE, 0, 0, InjectionInterop.OPEN_EXISTING, 0, 0);
            if (h != 0 && h != InjectionInterop.INVALID_HANDLE_VALUE)
            {
                _handle = h;
                return true;
            }
            Thread.Sleep(100);
        }
        _handle = 0;
        return false;
    }

    public void Configure(nint hwnd) => Send(Pack(CMD_CONFIG, hwnd: unchecked((ulong)hwnd.ToInt64())));

    public void SendMouse(uint msg, int x, int y, uint flags, int wheel)
        => Send(Pack(CMD_MOUSE, msg, x, y, flags, wheel));

    public void SendKey(uint msg, uint vk, uint scan) => Send(Pack(CMD_KEY, msg: msg, vk: vk, scan: scan));

    public void Clear() => Send(Pack(CMD_CLEAR));

    private bool Send(byte[] payload)
    {
        if (!Connected && !Connect())
            return false;
        if (!InjectionInterop.WriteFile(_handle, payload, (uint)payload.Length, out uint written, 0)
            || written != payload.Length)
        {
            Dispose();
            return false;
        }
        return true;
    }

    private static byte[] Pack(uint type, uint msg = 0, int x = 0, int y = 0,
        uint flags = 0, int wheel = 0, uint vk = 0, uint scan = 0, ulong hwnd = 0)
    {
        var b = new byte[40];
        Span<byte> s = b;
        BinaryPrimitives.WriteUInt32LittleEndian(s[0..], type);
        BinaryPrimitives.WriteUInt32LittleEndian(s[4..], msg);
        BinaryPrimitives.WriteInt32LittleEndian(s[8..], x);
        BinaryPrimitives.WriteInt32LittleEndian(s[12..], y);
        BinaryPrimitives.WriteUInt32LittleEndian(s[16..], flags);
        BinaryPrimitives.WriteInt32LittleEndian(s[20..], wheel);
        BinaryPrimitives.WriteUInt32LittleEndian(s[24..], vk);
        BinaryPrimitives.WriteUInt32LittleEndian(s[28..], scan);
        BinaryPrimitives.WriteUInt64LittleEndian(s[32..], hwnd);
        return b;
    }

    public void Dispose()
    {
        if (_handle != 0 && _handle != InjectionInterop.INVALID_HANDLE_VALUE)
            InjectionInterop.CloseHandle(_handle);
        _handle = 0;
    }
}
