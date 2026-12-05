using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using RevelationMultiSync.ViewModels;

namespace RevelationMultiSync.Pages;

public sealed partial class MacroPage : Page
{
    public MacroViewModel ViewModel { get; }

    public MacroPage()
    {
        ViewModel = App.Services.GetRequiredService<MacroViewModel>();
        InitializeComponent();
        ViewModel.RefreshMacros();
    }
}
