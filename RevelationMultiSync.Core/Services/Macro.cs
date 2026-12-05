using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using RevelationMultiSync.Core.Models;

namespace RevelationMultiSync.Core.Services;

// Phase 3 — port of autosync/macro.py. Record/replay input as JSON macros.

/// <summary>Collects events with timestamps relative to the first recorded one.</summary>
public sealed class Recorder
{
    private readonly List<InputEvent> _events = new();
    private readonly object _lock = new();
    private double? _t0;

    public void Add(InputEvent ev, double now)
    {
        lock (_lock)
        {
            _t0 ??= now;
            ev.T = Math.Round(now - _t0.Value, 4);
            _events.Add(ev);
        }
    }

    public List<InputEvent> Take()
    {
        lock (_lock)
        {
            var events = _events.ToList();
            _events.Clear();
            _t0 = null;
            return events;
        }
    }
}

/// <summary>Replay events on target windows <c>loops</c> times with a pause between loops.</summary>
public sealed class MacroPlayer
{
    private readonly List<InputEvent> _events;
    private readonly List<nint> _targets;
    private readonly int _loops;
    private readonly double _delay;
    private readonly double _speed;
    private readonly Action<string>? _onDone;
    private readonly ManualResetEventSlim _halt = new(false);
    private Thread? _thread;

    public MacroPlayer(IEnumerable<InputEvent> events, IEnumerable<nint> targets,
        int loops = 1, double delay = 0.0, double speed = 1.0, Action<string>? onDone = null)
    {
        _events = events.ToList();
        _targets = targets.ToList();
        _loops = Math.Max(1, loops);
        _delay = Math.Max(0.0, delay);
        _speed = Math.Max(0.05, speed);
        _onDone = onDone;
    }

    public bool IsRunning => _thread is { IsAlive: true };

    public void Start()
    {
        _thread = new Thread(Run) { IsBackground = true, Name = "macro-player" };
        _thread.Start();
    }

    public void Stop() => _halt.Set();

    private void Run()
    {
        string reason = "finished";
        try
        {
            for (int loop = 0; loop < _loops; loop++)
            {
                var start = Stopwatch.StartNew();
                foreach (var ev in _events)
                {
                    double wait = ev.T / _speed - start.Elapsed.TotalSeconds;
                    if (wait > 0 && _halt.Wait(TimeSpan.FromSeconds(wait))) { reason = "stopped"; return; }
                    if (_halt.IsSet) { reason = "stopped"; return; }
                    foreach (nint hwnd in _targets)
                        Mapping.Dispatch(ev, hwnd);
                }
                if (loop + 1 < _loops && _halt.Wait(TimeSpan.FromSeconds(_delay))) { reason = "stopped"; return; }
            }
        }
        finally
        {
            _onDone?.Invoke(reason);
        }
    }
}

/// <summary>Save/load/list macro JSON files (format-compatible with the Python macros/*.json).</summary>
public static class MacroStore
{
    public const int FormatVersion = 1;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    public static string SafeName(string name)
    {
        string cleaned = Regex.Replace(name ?? "", @"[^\w\- ]+", "_").Trim();
        return cleaned.Length > 0 ? cleaned : DateTime.Now.ToString("'macro_'yyyyMMdd_HHmmss");
    }

    public static string Save(string folder, string name, IReadOnlyList<InputEvent> events)
    {
        Directory.CreateDirectory(folder);
        string safe = SafeName(name);
        string path = Path.Combine(folder, safe + ".json");
        int counter = 2;
        while (File.Exists(path))
            path = Path.Combine(folder, $"{safe}_{counter++}.json");

        var file = new MacroFile
        {
            Version = FormatVersion,
            Name = Path.GetFileNameWithoutExtension(path),
            Created = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"),
            Duration = events.Count > 0 ? events[^1].T : 0.0,
            Events = events.ToList(),
        };
        File.WriteAllText(path, JsonSerializer.Serialize(file, JsonOpts));
        return path;
    }

    public static List<InputEvent> Load(string path)
    {
        MacroFile? file = JsonSerializer.Deserialize<MacroFile>(File.ReadAllText(path), JsonOpts);
        return file?.Events ?? new List<InputEvent>();
    }

    public static List<string> List(string folder)
    {
        if (!Directory.Exists(folder))
            return new List<string>();
        return Directory.GetFiles(folder, "*.json")
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .ToList();
    }

    private sealed class MacroFile
    {
        public int Version { get; set; } = FormatVersion;
        public string Name { get; set; } = "";
        public string Created { get; set; } = "";
        public double Duration { get; set; }
        public List<InputEvent> Events { get; set; } = new();
    }
}
