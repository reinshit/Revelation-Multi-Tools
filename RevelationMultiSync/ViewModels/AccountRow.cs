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

    // Password reveal: Account.Password is already decrypted (DPAPI) by the store on Load.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PasswordMasked))]
    private bool revealed;

    public string PasswordMasked
    {
        get
        {
            string p = Account.Password ?? "";
            if (p.Length == 0) return "(none)";
            return Revealed ? p : new string('•', Math.Clamp(p.Length, 6, 12));
        }
    }

    public AccountRow(Account account) => Account = account;
}
