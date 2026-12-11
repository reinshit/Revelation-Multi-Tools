using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Dispatching;
using RevelationMultiSync.Core.Models;
using RevelationMultiSync.Core.Services;
using RevelationMultiSync.Services;

namespace RevelationMultiSync.ViewModels;

public sealed partial class AccountsViewModel : ObservableObject
{
    private readonly IAccountStore _store;
    private readonly ILoginService _login;
    private readonly LogService _log;
    private readonly DispatcherQueue _dispatcher;

    public ObservableCollection<AccountRow> Accounts { get; } = new();
    public string[] WindowModes { get; } = { "hidden", "show", "headless" };

    [ObservableProperty] private string windowMode = "hidden";

    public AccountsViewModel(IAccountStore store, ILoginService login, LogService log)
    {
        _store = store;
        _login = login;
        _log = log;
        _dispatcher = DispatcherQueue.GetForCurrentThread();
        try { _store.Load(); } catch { }
        Reload();
    }

    /// <summary>Refresh the list from the store — call after another VM adds accounts to the vault.</summary>
    public void Reload()
    {
        Accounts.Clear();
        foreach (Account a in _store.List())
            Accounts.Add(new AccountRow(a));
    }

    public int NextCid() => _store.List().Select(a => a.Cid).DefaultIfEmpty(-1).Max() + 1;

    public Account? Get(string name) => _store.Get(name);

    public void AddAccount(string name, string user, string password, int cid)
    {
        _store.Add(new Account { Name = name, User = user, Password = password, Cid = cid });
        _store.Save();
        Reload();
    }

    public void UpdateAccount(string oldName, string name, string user, string password, int cid)
    {
        Account? existing = _store.Get(oldName);
        _store.Update(oldName, new Account
        {
            Name = name, User = user, Password = password, Cid = cid,
            Tid = existing?.Tid ?? "", Proxy = existing?.Proxy ?? "",
        });
        _store.Save();
        Reload();
    }

    public void DeleteAccount(string name)
    {
        if (_store.Delete(name)) { _store.Save(); Reload(); }
    }

    /// <summary>Bulk-import from a file: an accounts.dat (DPAPI — only decrypts on the same Windows
    /// user/machine) or a JSON export [{username,password,phone}]. New names are added to the vault;
    /// existing names are skipped. Returns (added, skipped).</summary>
    public (int added, int skipped) ImportAccounts(string path)
    {
        int added = 0, skipped = 0;
        string text = File.ReadAllText(path);
        var incoming = new List<(string name, string user, string pass, int cid)>();

        if (text.Contains("password_enc"))
        {
            // accounts.dat — decrypt via a temp store
            var tmp = new AccountStore(path);
            tmp.Load();
            foreach (Account a in tmp.List())
                incoming.Add((a.Name, a.User, a.Password, a.Cid));
        }
        else
        {
            using JsonDocument doc = JsonDocument.Parse(text);
            if (doc.RootElement.ValueKind == JsonValueKind.Array)
                foreach (JsonElement el in doc.RootElement.EnumerateArray())
                {
                    string user =
                        el.TryGetProperty("username", out JsonElement u1) ? u1.GetString() ?? "" :
                        el.TryGetProperty("user", out JsonElement u2) ? u2.GetString() ?? "" : "";
                    string pass = el.TryGetProperty("password", out JsonElement pw) ? pw.GetString() ?? "" : "";
                    if (user.Length == 0) continue;
                    incoming.Add((user, user, pass, -1));
                }
        }

        foreach ((string name, string user, string pass, int cid) in incoming)
        {
            if (string.IsNullOrEmpty(name) || _store.Get(name) is not null) { skipped++; continue; }
            try
            {
                _store.Add(new Account { Name = name, User = user, Password = pass, Cid = cid >= 0 ? cid : NextCid() });
                added++;
            }
            catch { skipped++; }
        }
        if (added > 0) _store.Save();
        Reload();
        return (added, skipped);
    }

    [RelayCommand]
    public void LaunchAll()
    {
        var rows = Accounts.ToList();
        if (rows.Count == 0) { _log.Log("No accounts to launch."); return; }
        _log.Log($"Launch All: {rows.Count} account(s), one at a time.");
        Task.Run(async () =>
        {
            foreach (AccountRow row in rows)
                await LaunchRowAsync(row);
            _dispatcher.TryEnqueue(() => _log.Log("Launch All finished."));
        });
    }

    public void Launch(AccountRow row)
    {
        if (row.Busy) return;
        Task.Run(() => LaunchRowAsync(row));
    }

    private async Task LaunchRowAsync(AccountRow row)
    {
        _dispatcher.TryEnqueue(() => { row.Busy = true; row.Status = "launching…"; });
        string name = row.Account.Name;

        void Status(string msg) => _dispatcher.TryEnqueue(() =>
        {
            row.Status = msg.Length > 30 ? msg[..30] : msg;
            _log.Log($"[{name}] {msg}");
        });

        bool ok = false;
        try
        {
            ok = await _login.LoginAccountAsync(row.Account, window: WindowMode, method: "zing", onStatus: Status);
        }
        catch (Exception ex)
        {
            _dispatcher.TryEnqueue(() => _log.Log($"[{name}] error: {ex.Message}"));
        }

        bool result = ok;
        _dispatcher.TryEnqueue(() =>
        {
            row.Busy = false;
            row.Status = result ? "logged in" : "failed";
        });
    }
}
