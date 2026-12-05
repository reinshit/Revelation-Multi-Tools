using RevelationMultiSync.Core.Models;

namespace RevelationMultiSync.Core.Services;

/// <summary>TRACK 1a — window discovery, geometry, arrange, show/hide, captions, DPI.</summary>
public interface IWin32InteropService
{
    IReadOnlyList<GameWindow> FindGameWindows(
        bool includeAll = false, string titleFilter = "", IEnumerable<string>? extraProcesses = null);

    /// <summary>Window rect in screen px: (x, y, width, height).</summary>
    (int X, int Y, int Width, int Height) WindowRect(nint hwnd);

    /// <summary>Client area in screen px: (x, y, width, height).</summary>
    (int X, int Y, int Width, int Height) ClientRectScreen(nint hwnd);

    void ShowWindow(nint hwnd, bool show);

    /// <summary>Grid-arrange windows; returns the number moved.</summary>
    int Arrange(IReadOnlyList<GameWindow> windows,
        int columns, int left, int top, int width = 0, int height = 0, int gap = 0);

    void SetCaption(nint hwnd, string title);

    bool IsAdmin();
    void SetDpiAware();
}

/// <summary>TRACK 1b — load a native DLL into a target via CreateRemoteThread + LoadLibraryW.</summary>
public interface IInjectorService
{
    /// <summary>Inject <paramref name="dllPath"/> into <paramref name="pid"/>.
    /// Throws <see cref="InjectionException"/> on failure.</summary>
    void Inject(int pid, string dllPath);
}

/// <summary>TRACK 1b — client of syncinput.dll's named pipe <c>\\.\pipe\autosync_&lt;pid&gt;</c>.
/// Writes 40-byte little-endian Cmd structs (see ROADMAP §4).</summary>
public interface IPipeClient : IDisposable
{
    bool Connected { get; }
    bool Connect();
    void Configure(nint hwnd);
    void SendMouse(uint msg, int x, int y, uint flags, int wheel);
    void SendKey(uint msg, uint vk, uint scan);
    void Clear();
}

/// <summary>TRACK 1c — DPAPI-encrypted credential store (reads existing accounts.dat).</summary>
public interface IAccountStore
{
    IReadOnlyList<Account> List();
    Account? Get(string name);
    void Add(Account account);
    void Update(string name, Account updated);
    bool Delete(string name);
    void Load();
    void Save();
}

/// <summary>TRACK 1c — JSON app settings.</summary>
public interface ISettingsService
{
    AppSettings Settings { get; }
    void Load();
    void Save();
}

public sealed class InjectionException : Exception
{
    public InjectionException(string message) : base(message) { }
}
