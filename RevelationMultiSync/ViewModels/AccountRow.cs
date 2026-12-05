using CommunityToolkit.Mvvm.ComponentModel;
using RevelationMultiSync.Core.Models;

namespace RevelationMultiSync.ViewModels;

public sealed partial class AccountRow : ObservableObject
{
    public Account Account { get; }

    public string Name => Account.Name;
    public string Subtitle => $"{Account.User}  ·  slot {Account.Cid}";

    [ObservableProperty] private string status = "idle";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanLaunch))]
    private bool busy;

    public bool CanLaunch => !Busy;

    public AccountRow(Account account) => Account = account;
}
