using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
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
}
