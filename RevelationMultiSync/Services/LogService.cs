namespace RevelationMultiSync.Services;

/// <summary>App-wide log sink. ViewModels/engine call Log(); MainWindow shows it in the Log pane.</summary>
public sealed class LogService
{
    public event Action<string>? Appended;

    public void Log(string line) => Appended?.Invoke(line);
}
