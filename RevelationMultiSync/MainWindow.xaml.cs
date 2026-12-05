using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RevelationMultiSync.Pages;
using RevelationMultiSync.Services;

namespace RevelationMultiSync;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Standard;
        AppWindow.SetIcon("Assets/AppIcon.ico");
        AppWindow.Resize(new Windows.Graphics.SizeInt32(840, 580));  // compact default

        App.Services.GetRequiredService<LogService>().Appended += OnLog;
        Closed += OnMainClosed;

        NavFrame.Navigate(typeof(AccountsPage));
    }

    private void OnMainClosed(object sender, WindowEventArgs args)
    {
        // Don't leave hooks running, or any instance hidden / frozen / render-off.
        try { App.Services.GetRequiredService<Core.Services.ISyncEngine>().Dispose(); } catch { }
        try { App.Services.GetRequiredService<ViewModels.PerformanceViewModel>().ReleaseAll(); } catch { }
    }

    private void OnLog(string line)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            LogBox.Text += $"[{DateTime.Now:HH:mm:ss}] {line}\n";
            LogBox.Select(LogBox.Text.Length, 0);  // move caret to the end so it scrolls
            if (LogExpander is { IsExpanded: false })
                LogExpander.IsExpanded = true;
        });
    }

    private void TitleBar_PaneToggleRequested(TitleBar sender, object args)
    {
        NavView.IsPaneOpen = !NavView.IsPaneOpen;
    }

    private void TitleBar_BackRequested(TitleBar sender, object args)
    {
        if (NavFrame.CanGoBack)
        {
            NavFrame.GoBack();
        }
    }

    private void NavView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is not NavigationViewItem item || item.Tag is not string tag)
        {
            return;
        }

        System.Type? page = tag switch
        {
            "accounts" => typeof(AccountsPage),
            "zingidgen" => typeof(ZingIdGenPage),
            "sync" => typeof(SyncPage),
            "macro" => typeof(MacroPage),
            "performance" => typeof(PerformancePage),
            "layout" => typeof(LayoutPage),
            _ => null,
        };

        if (page is not null && NavFrame.CurrentSourcePageType != page)
        {
            NavFrame.Navigate(page);
        }
    }
}
