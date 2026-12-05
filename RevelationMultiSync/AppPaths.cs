namespace RevelationMultiSync;

/// <summary>Resolves on-disk locations: user data under %LOCALAPPDATA%\RevelationMultiSync,
/// native mods next to the exe (bin\...\native\, copied by the csproj).</summary>
internal static class AppPaths
{
    public static string ExeDir => AppContext.BaseDirectory;

    public static string SyncInputDll => Path.Combine(ExeDir, "native", "syncinput.dll");
    public static string LiteboxDll => Path.Combine(ExeDir, "native", "litebox.dll");
    public static string OAuthHookDll => Path.Combine(ExeDir, "native", "oauth_hook.dll");

    public static string DataDir
    {
        get
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "RevelationMultiSync");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    public static string SettingsFile => Path.Combine(DataDir, "settings.json");
    public static string AccountsFile => Path.Combine(DataDir, "accounts.dat");
    public static string MacroDir => Path.Combine(DataDir, "macros");
    public static string RevloginConfig => Path.Combine(DataDir, "revlogin_config.json");
    public static string LoginProfilesDir => Path.Combine(DataDir, "login_profiles");

    // TODO: make this a setting. The Revelation PC client path.
    public static string GamePath => @"G:\LVLUP\Revelation\tym.exe";
}
