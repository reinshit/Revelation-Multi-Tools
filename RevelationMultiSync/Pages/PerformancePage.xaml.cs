using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RevelationMultiSync.ViewModels;

namespace RevelationMultiSync.Pages;

public sealed partial class PerformancePage : Page
{
    public PerformanceViewModel ViewModel { get; }

    public PerformancePage()
    {
        ViewModel = App.Services.GetRequiredService<PerformanceViewModel>();
        InitializeComponent();
        ViewModel.Rescan();
    }

    private static PerfRow? RowOf(object sender) => (sender as FrameworkElement)?.DataContext as PerfRow;

    private void OnInject(object sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is { } row) ViewModel.Inject(row);
    }

    private async void OnRenderToggled(object sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is not { Injected: true } row) return;
        if (sender is not ToggleSwitch ts) return;

        // Turning render OFF is the disruptive one — confirm, since fully restoring the world
        // afterwards may need a game restart. Render ON needs no warning.
        if (!ts.IsOn)
        {
            var dlg = new ContentDialog
            {
                Title = "Matikan Render?",
                Content = "Dunia berhenti digambar — RAM & GPU paling hemat, bot tetap jalan. "
                        + "Tapi untuk mengembalikan tampilan sepenuhnya mungkin perlu restart game.",
                PrimaryButtonText = "Matikan Render",
                CloseButtonText = "Batal",
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = XamlRoot,
            };
            if (await dlg.ShowAsync() != ContentDialogResult.Primary)
            {
                ts.IsOn = true;   // revert; re-fires Toggled with IsOn=true (writes render on, no loop)
                return;
            }
        }
        ViewModel.OnRowRenderChanged(row);
    }

    private void OnLiteToggled(object sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is { Injected: true } row) ViewModel.OnRowLiteChanged(row);
    }

    private void OnHide(object sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is { } row) ViewModel.ToggleHide(row);
    }

    private void OnSuspend(object sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is { } row) ViewModel.ToggleSuspend(row);
    }

    private void OnLock(object sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is { } row) ViewModel.ToggleLock(row);
    }
}
