using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RevelationMultiSync.ViewModels;

namespace RevelationMultiSync.Pages;

public sealed partial class AccountsPage : Page
{
    public AccountsViewModel ViewModel { get; }

    public AccountsPage()
    {
        ViewModel = App.Services.GetRequiredService<AccountsViewModel>();
        InitializeComponent();
    }

    private static AccountRow? RowOf(object sender) => (sender as FrameworkElement)?.DataContext as AccountRow;

    private void OnAdd(object sender, RoutedEventArgs e) => _ = ShowAccountDialogAsync(null);

    private async void OnImport(object sender, RoutedEventArgs e)
    {
        try
        {
            nint hwnd = App.MainWindow is null ? 0 : WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow);
            string? path = Win32OpenDialog.PickOpen(hwnd,
                ("Accounts (accounts.dat / *.json)", "*.dat;*.json"),
                ("All files", "*.*"));
            if (path is null) return;  // cancelled

            (int added, int skipped) = ViewModel.ImportAccounts(path);
            await InfoAsync("Import accounts",
                $"Imported {added} account(s).\nSkipped {skipped} (already in vault or invalid).\n\nFrom:\n{path}");
        }
        catch (Exception ex)
        {
            await InfoAsync("Import failed", ex.Message);
        }
    }

    private Task InfoAsync(string title, string msg) => new ContentDialog
    {
        Title = title,
        Content = msg,
        CloseButtonText = "OK",
        XamlRoot = XamlRoot,
    }.ShowAsync().AsTask();

    private void OnEdit(object sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is { } row) _ = ShowAccountDialogAsync(row);
    }

    private void OnLaunch(object sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is { } row) ViewModel.Launch(row);
    }

    private async void OnDelete(object sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is not { } row) return;
        var confirm = new ContentDialog
        {
            Title = "Delete account",
            Content = $"Delete account '{row.Account.Name}'?",
            PrimaryButtonText = "Delete",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot,
        };
        if (await confirm.ShowAsync() == ContentDialogResult.Primary)
            ViewModel.DeleteAccount(row.Account.Name);
    }

    private async Task ShowAccountDialogAsync(AccountRow? existing)
    {
        var nameBox = new TextBox { Header = "Name (label)", Text = existing?.Account.Name ?? "" };
        var userBox = new TextBox { Header = "Zing username", Text = existing?.Account.User ?? "" };
        var passBox = new PasswordBox { Header = "Password", Password = existing?.Account.Password ?? "" };
        var cidBox = new NumberBox
        {
            Header = "Slot / cid",
            Minimum = 0,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact,
            Value = existing?.Account.Cid ?? ViewModel.NextCid(),
        };
        var panel = new StackPanel { Spacing = 10, MinWidth = 300 };
        panel.Children.Add(nameBox);
        panel.Children.Add(userBox);
        panel.Children.Add(passBox);
        panel.Children.Add(cidBox);

        var dlg = new ContentDialog
        {
            Title = existing is null ? "Add account" : "Edit account",
            PrimaryButtonText = "Save",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            Content = panel,
            XamlRoot = XamlRoot,
        };

        if (await dlg.ShowAsync() != ContentDialogResult.Primary) return;

        string name = nameBox.Text.Trim();
        string user = userBox.Text.Trim();
        if (name.Length == 0 || user.Length == 0) return;
        int cid = double.IsNaN(cidBox.Value) ? 0 : (int)cidBox.Value;

        try
        {
            if (existing is null) ViewModel.AddAccount(name, user, passBox.Password, cid);
            else ViewModel.UpdateAccount(existing.Account.Name, name, user, passBox.Password, cid);
        }
        catch (Exception ex)
        {
            await new ContentDialog
            {
                Title = "Error",
                Content = ex.Message,
                CloseButtonText = "OK",
                XamlRoot = XamlRoot,
            }.ShowAsync();
        }
    }
}
