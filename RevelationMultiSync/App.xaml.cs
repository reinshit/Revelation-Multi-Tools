using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using RevelationMultiSync.Core.Services;
using RevelationMultiSync.Services;
using RevelationMultiSync.ViewModels;

namespace RevelationMultiSync;

/// <summary>Application entry point + dependency-injection container.</summary>
public partial class App : Application
{
    private Window? _window;

    public static IServiceProvider Services { get; private set; } = null!;

    /// <summary>The main window — needed for owner HWND (file pickers etc.).</summary>
    public static Window? MainWindow { get; private set; }

    public App()
    {
        InitializeComponent();
        Services = ConfigureServices();
        Services.GetRequiredService<ISettingsService>().Load();
    }

    private static IServiceProvider ConfigureServices()
    {
        var sc = new ServiceCollection();

        sc.AddSingleton<LogService>();

        // Core services (Phase 1 + Phase 3)
        sc.AddSingleton<IWin32InteropService, Win32InteropService>();
        sc.AddSingleton<IInjectorService, InjectorService>();
        sc.AddSingleton<ISettingsService>(_ => new SettingsService(AppPaths.SettingsFile));
        sc.AddSingleton<IAccountStore>(_ => new AccountStore(AppPaths.AccountsFile));
        sc.AddSingleton<ISyncEngine>(sp =>
            new SyncEngine(sp.GetRequiredService<IInjectorService>(), AppPaths.SyncInputDll));
        sc.AddSingleton<IPerfController>(sp =>
            new PerfController(sp.GetRequiredService<IInjectorService>(),
                sp.GetRequiredService<IWin32InteropService>(), AppPaths.LiteboxDll));
        sc.AddSingleton<ILoginService>(sp =>
            new LoginService(sp.GetRequiredService<IInjectorService>(),
                AppPaths.OAuthHookDll, sp.GetRequiredService<ISettingsService>(),
                AppPaths.RevloginConfig, AppPaths.LoginProfilesDir));
        sc.AddSingleton<IAccountCreatorService, AccountCreatorService>();
        sc.AddSingleton<CaptionRenamer>();

        // ViewModels
        sc.AddSingleton<SyncViewModel>();
        sc.AddSingleton<PerformanceViewModel>();
        sc.AddSingleton<AccountsViewModel>();
        sc.AddSingleton<ZingIdGenViewModel>();
        sc.AddSingleton<MacroViewModel>();
        sc.AddSingleton<LayoutViewModel>();

        return sc.BuildServiceProvider();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _window = new MainWindow();
        MainWindow = _window;
        _window.Activate();
    }
}
