namespace RevelationMultiSync.Core.Models;

/// <summary>A top-level game/emulator window discovered by <c>IWin32InteropService</c>.</summary>
public sealed record GameWindow(
    nint Hwnd,
    string Title,
    string ClassName,
    int Pid,
    string Process,
    string Kind)
{
    /// <summary>Re-checked by the service (IsWindow); a snapshot value here.</summary>
    public bool Alive { get; init; } = true;
}
