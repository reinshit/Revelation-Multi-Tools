using RevelationMultiSync.Core.Models;

namespace RevelationMultiSync.Core.Services;

/// <summary>Phase 3 — mirror input from a master window to slaves (port of sync.SyncEngine).</summary>
public interface ISyncEngine : IDisposable
{
    /// <summary>(kind, text): kind is "hotkey" (text = toggle_sync|toggle_record|stop_playback) or "log".</summary>
    event Action<string, string>? Notify;

    bool SyncEnabled { get; set; }
    bool SyncMouseMove { get; set; }
    bool InjectMode { get; set; }
    double MoveIntervalSeconds { get; set; }
    bool HooksActive { get; }

    /// <summary>Install the LL hooks + start the worker. Returns "" on success, else an error string.</summary>
    string Start();
    void Shutdown();

    void SetTargets(GameWindow? master, IReadOnlyList<GameWindow> slaves);

    IReadOnlyList<(GameWindow Slave, bool Ok, string Message)> ArmInjection(IReadOnlyList<GameWindow> slaves);
    void ClearInjection();
    void CloseInjection();

    void StartRecording();
    IReadOnlyList<InputEvent> StopRecording();
}
