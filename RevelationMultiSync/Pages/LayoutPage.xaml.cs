using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using RevelationMultiSync.ViewModels;

namespace RevelationMultiSync.Pages;

public sealed partial class LayoutPage : Page
{
    public LayoutViewModel ViewModel { get; }

    public LayoutPage()
    {
        ViewModel = App.Services.GetRequiredService<LayoutViewModel>();
        InitializeComponent();
    }
}
