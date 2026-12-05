using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RevelationMultiSync.ViewModels;

namespace RevelationMultiSync.Pages;

public sealed partial class ZingIdGenPage : Page
{
    public ZingIdGenViewModel ViewModel { get; }

    public ZingIdGenPage()
    {
        ViewModel = App.Services.GetRequiredService<ZingIdGenViewModel>();
        InitializeComponent();
    }

    private async void OnSaveJson(object sender, RoutedEventArgs e)
    {
        // A whole-handler guard: this app runs elevated, where the WinRT FileSavePicker crashes —
        // we use the Win32 IFileDialog instead, and never let an exception reach the dispatcher.
        try
        {
            nint hwnd = App.MainWindow is null ? 0 : WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow);
            string suggested = $"zingid_accounts_{DateTime.Now:yyyyMMdd_HHmmss}";

            string? path = Win32SaveDialog.PickSave(hwnd, suggested, "json", "JSON file");
            if (path is null) return;  // cancelled

            int n = await ViewModel.SaveJsonAsync(path);
            await InfoAsync($"Saved {n} account(s) to:\n{path}");
        }
        catch (Exception ex)
        {
            await InfoAsync($"Save failed: {ex.Message}");
        }
    }

    private Task InfoAsync(string msg) => new ContentDialog
    {
        Title = "Save as JSON",
        Content = msg,
        CloseButtonText = "OK",
        XamlRoot = XamlRoot,
    }.ShowAsync().AsTask();
}
