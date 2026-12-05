using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RevelationMultiSync.Core.Services;
using RevelationMultiSync.Services;
using RevelationMultiSync.ViewModels;

namespace RevelationMultiSync.Pages;

public sealed partial class SyncPage : Page
{
    public SyncViewModel ViewModel { get; }

    public SyncPage()
    {
        ViewModel = App.Services.GetRequiredService<SyncViewModel>();
        InitializeComponent();
    }

    private void OnThumbnails(object sender, RoutedEventArgs e)
    {
        var hwnds = ViewModel.IncludedWindows().Select(w => w.Hwnd).ToList();
        if (hwnds.Count == 0)
        {
            App.Services.GetRequiredService<LogService>().Log("No windows to show — scan + join on this page first.");
            return;
        }
        new ThumbnailWindow(hwnds).Show();
    }
}
