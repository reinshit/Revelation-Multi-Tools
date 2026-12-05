using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RevelationMultiSync.Pages;

namespace RevelationMultiSync;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        AppWindow.SetIcon("Assets/AppIcon.ico");

        NavFrame.Navigate(typeof(AccountsPage));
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
