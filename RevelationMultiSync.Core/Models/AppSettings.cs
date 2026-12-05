namespace RevelationMultiSync.Core.Models;

/// <summary>Persisted app settings (JSON), mirroring the Python <c>config.DEFAULTS</c>.</summary>
public sealed class AppSettings
{
    public bool IncludeAllWindows { get; set; }
    public string TitleFilter { get; set; } = "";
    public List<string> ExtraProcessNames { get; set; } = new();
    public bool SyncMouseMove { get; set; } = true;
    public bool InjectMode { get; set; }
    public int MoveHz { get; set; } = 60;
    public string RenamePattern { get; set; } = "AutoSync {n}";
    public string GamePath { get; set; } = @"G:\LVLUP\Revelation\tym.exe";
    public LayoutPreset Layout { get; set; } = new();
    public MacroSettings Macro { get; set; } = new();
}

public sealed class LayoutPreset
{
    public int Columns { get; set; } = 4;
    public int Left { get; set; }
    public int Top { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public int Gap { get; set; }
}

public sealed class MacroSettings
{
    public int Loops { get; set; } = 1;
    public double Delay { get; set; } = 2.0;
    public double Speed { get; set; } = 1.0;
}
