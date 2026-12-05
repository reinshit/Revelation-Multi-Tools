using RevelationMultiSync.Core.Models;

namespace RevelationMultiSync.Core.Services;

// TRACK 1c — port of autosync/config.py. System.Text.Json <-> settings.json, merged over defaults.
// App dir: %LOCALAPPDATA%\RevelationMultiSync (create if missing). Preserve the Python key names
// where existing settings.json files should still load.
public sealed class SettingsService : ISettingsService
{
    private readonly string _path;

    public SettingsService(string? path = null)
        => _path = path ?? "settings.json";

    public AppSettings Settings => throw new NotImplementedException();
    public void Load() => throw new NotImplementedException();
    public void Save() => throw new NotImplementedException();
}
