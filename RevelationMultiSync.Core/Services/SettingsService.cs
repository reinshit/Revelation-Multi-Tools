using System.Text.Json;
using RevelationMultiSync.Core.Models;

namespace RevelationMultiSync.Core.Services;

// TRACK 1c — port of autosync/config.py. System.Text.Json <-> settings.json.
// SnakeCaseLower maps the Python keys (include_all_windows, title_filter, ...) to AppSettings;
// missing keys keep the AppSettings defaults (same effect as config._merge over DEFAULTS).
public sealed class SettingsService : ISettingsService
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        WriteIndented = true,
    };

    private readonly string _path;
    private AppSettings _settings = new();

    public SettingsService(string? path = null) => _path = path ?? "settings.json";

    public AppSettings Settings => _settings;

    public void Load()
    {
        try
        {
            string text = File.ReadAllText(_path);
            _settings = JsonSerializer.Deserialize<AppSettings>(text, JsonOpts) ?? new AppSettings();
        }
        catch (IOException) { _settings = new AppSettings(); }
        catch (UnauthorizedAccessException) { _settings = new AppSettings(); }
        catch (JsonException) { _settings = new AppSettings(); }
    }

    public void Save()
    {
        string? dir = Path.GetDirectoryName(Path.GetFullPath(_path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(_path, JsonSerializer.Serialize(_settings, JsonOpts));
    }
}
