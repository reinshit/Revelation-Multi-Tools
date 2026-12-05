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

    private void OnRenderToggled(object sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is { Injected: true } row) ViewModel.OnRowRenderChanged(row);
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
}
