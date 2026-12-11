using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Dispatching;
using RevelationMultiSync.Core.Models;
using RevelationMultiSync.Core.Services;
using RevelationMultiSync.Services;

namespace RevelationMultiSync.ViewModels;

/// <summary>One line in the ZingID Gen results list.</summary>
public sealed partial class CreatedRow : ObservableObject
{
    public int Index { get; }
    [ObservableProperty] private string username = "";
    [ObservableProperty] private string password = "";
    [ObservableProperty] private string phone = "";
    [ObservableProperty] private string status = "";

    public CreatedRow(int index) => Index = index;
}

/// <summary>Drives the "ZingID Gen" tab: batch-creates Zing accounts, shows each result live, and
/// (optionally) saves each success to the vault. Export writes the successful rows to JSON.</summary>
public sealed partial class ZingIdGenViewModel : ObservableObject
{
    private readonly IAccountCreatorService _creator;
    private readonly AccountsViewModel _accounts;
    private readonly LogService _log;
    private readonly DispatcherQueue _dispatcher;
    private CancellationTokenSource? _cts;

    public ObservableCollection<CreatedRow> Results { get; } = new();

    [ObservableProperty] private string prefix = "rev";
    [ObservableProperty] private double count = 5;
    [ObservableProperty] private bool headless = true;
    [ObservableProperty] private bool addToVault = true;
    [ObservableProperty] private bool busy;
    [ObservableProperty] private string summary = "Idle.";

    [ObservableProperty] private bool useProxy;
    [ObservableProperty] private string proxyList = "";

    /// <summary>Live hint under the proxy box: how many lines parsed OK.</summary>
    public string ProxyHint
    {
        get
        {
            if (!UseProxy) return "Proxy off — connecting directly.";
            int n = ProxySpec.ParseList(ProxyList).Count;
            return n == 0
                ? "No valid proxy yet. One per line: host:port · host:port:user:pass · socks5://host:port"
                : $"{n} proxy loaded — rotating one per account.";
        }
    }

    partial void OnUseProxyChanged(bool value) => OnPropertyChanged(nameof(ProxyHint));
    partial void OnProxyListChanged(string value) => OnPropertyChanged(nameof(ProxyHint));

    public ZingIdGenViewModel(IAccountCreatorService creator, AccountsViewModel accounts, LogService log)
    {
        _creator = creator;
        _accounts = accounts;
        _log = log;
        _dispatcher = DispatcherQueue.GetForCurrentThread();
    }

    public bool HasResults => Results.Count > 0;

    [RelayCommand]
    private void Start()
    {
        if (Busy) return;
        int n = (int)Count;
        if (n < 1) n = 1;
        string pfx = Prefix;
        bool hl = Headless, vault = AddToVault;
        var proxies = UseProxy ? ProxySpec.ParseList(ProxyList) : new List<ProxySpec>();

        Busy = true;
        Summary = $"Creating {n}…";
        _cts = new CancellationTokenSource();
        CancellationToken ct = _cts.Token;
        _log.Log($"[ZingID Gen] start: {n} account(s), prefix '{pfx}', headless={hl}, vault={vault}, " +
                 (proxies.Count > 0 ? $"proxies={proxies.Count} (rotating)." : "no proxy."));

        Task.Run(async () =>
        {
            int ok = 0, done = 0;
            for (int i = 0; i < n; i++)
            {
                if (ct.IsCancellationRequested) break;

                var row = new CreatedRow(i + 1) { Status = "creating…" };
                _dispatcher.TryEnqueue(() => Results.Add(row));

                void Status(string m) => _dispatcher.TryEnqueue(() => _log.Log($"[gen {i + 1}/{n}] {m}"));

                ProxySpec? proxy = proxies.Count > 0 ? proxies[i % proxies.Count] : null;

                CreateResult r;
                try
                {
                    r = await _creator.CreateOneAsync(pfx, 10, hl, proxy, Status, ct);
                }
                catch (OperationCanceledException)
                {
                    _dispatcher.TryEnqueue(() => row.Status = "cancelled");
                    break;
                }
                catch (Exception ex)
                {
                    _dispatcher.TryEnqueue(() => { row.Status = "error"; _log.Log($"[gen] error: {ex.Message}"); });
                    done++;
                    continue;
                }

                done++;
                if (r.Success) ok++;
                string user = r.Username, pass = r.Password, ph = r.Phone, msg = r.Message;
                bool success = r.Success, cap = r.CaptchaBlocked;
                int okSnapshot = ok, doneSnapshot = done;

                _dispatcher.TryEnqueue(() =>
                {
                    row.Username = user;
                    row.Phone = ph;
                    row.Password = success ? pass : "";
                    row.Status = success ? "OK" : (cap ? "CAPTCHA" : "FAIL");

                    if (success)
                    {
                        _log.Log($"[gen] OK: {user}");
                        if (vault)
                        {
                            try { _accounts.AddAccount(user, user, pass, _accounts.NextCid()); }
                            catch (Exception ex) { _log.Log($"[gen] vault save failed for {user}: {ex.Message}"); }
                        }
                    }
                    else
                    {
                        _log.Log($"[gen] FAIL: {user} — {msg}");
                    }
                    Summary = $"{okSnapshot} OK / {doneSnapshot} tried";
                });
            }

            _dispatcher.TryEnqueue(() =>
            {
                Busy = false;
                Summary = $"Done: {ok} OK / {done} tried.";
                _log.Log($"[ZingID Gen] finished: {ok}/{done}.");
            });
            _cts?.Dispose();
            _cts = null;
        });
    }

    [RelayCommand]
    private void Stop()
    {
        _cts?.Cancel();
        _log.Log("[ZingID Gen] stop requested (finishes the current one).");
    }

    [RelayCommand]
    private void Clear()
    {
        if (Busy) return;
        Results.Clear();
        Summary = "Idle.";
    }

    /// <summary>Add every successful result to the Accounts vault (skips ones already there).</summary>
    [RelayCommand]
    private void AddToAccounts()
    {
        int added = 0, skipped = 0;
        foreach (CreatedRow r in Results.Where(r => r.Status == "OK" && !string.IsNullOrEmpty(r.Username)))
        {
            if (_accounts.Get(r.Username) is not null) { skipped++; continue; }
            try { _accounts.AddAccount(r.Username, r.Username, r.Password, _accounts.NextCid()); added++; }
            catch { skipped++; }
        }
        Summary = $"Added {added} to Accounts ({skipped} already there).";
        _log.Log($"[ZingID Gen] added {added} to vault ({skipped} skipped).");
    }

    /// <summary>Write the successful rows (username/password/phone) to a JSON file. Returns the count.</summary>
    public async Task<int> SaveJsonAsync(string path)
    {
        var rows = Results
            .Where(r => r.Status == "OK")
            .Select(r => new { username = r.Username, password = r.Password, phone = r.Phone })
            .ToList();
        string json = JsonSerializer.Serialize(rows, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(path, json);
        return rows.Count;
    }
}
