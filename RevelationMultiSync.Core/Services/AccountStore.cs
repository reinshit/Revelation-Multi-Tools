using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RevelationMultiSync.Core.Models;

namespace RevelationMultiSync.Core.Services;

// TRACK 1c — port of autosync/accounts.py.
// On disk: JSON list of { name, user, password_enc, cid, tid, proxy }. password_enc is a base64
// DPAPI blob (CurrentUser scope) — wire-compatible with the Python CryptProtectData format, so an
// existing accounts.dat decrypts here. Bad decrypt (copied machine/user) => empty password, no crash.
public sealed class AccountStore : IAccountStore
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        WriteIndented = true,
    };

    private readonly string _path;
    private readonly List<Account> _accounts = new();

    public AccountStore(string? path = null) => _path = path ?? "accounts.dat";

    public IReadOnlyList<Account> List() => _accounts.ToList();

    public Account? Get(string name) => _accounts.FirstOrDefault(a => a.Name == name);

    public void Add(Account account)
    {
        if (Get(account.Name) is not null)
            throw new InvalidOperationException($"account '{account.Name}' already exists");
        if (string.IsNullOrEmpty(account.Tid))
            account.Tid = Guid.NewGuid().ToString();
        _accounts.Add(account);
    }

    public void Update(string name, Account updated)
    {
        int idx = _accounts.FindIndex(a => a.Name == name);
        if (idx < 0)
            throw new KeyNotFoundException($"no account named '{name}'");
        if (updated.Name != name && Get(updated.Name) is not null)
            throw new InvalidOperationException($"account '{updated.Name}' already exists");
        if (string.IsNullOrEmpty(updated.Tid))
            updated.Tid = _accounts[idx].Tid.Length > 0 ? _accounts[idx].Tid : Guid.NewGuid().ToString();
        _accounts[idx] = updated;
    }

    public bool Delete(string name)
    {
        int idx = _accounts.FindIndex(a => a.Name == name);
        if (idx < 0) return false;
        _accounts.RemoveAt(idx);
        return true;
    }

    public void Load()
    {
        _accounts.Clear();
        string text;
        try { text = File.ReadAllText(_path); }
        catch (IOException) { return; }
        catch (UnauthorizedAccessException) { return; }

        List<AccountDto>? dtos;
        try { dtos = JsonSerializer.Deserialize<List<AccountDto>>(text, JsonOpts); }
        catch (JsonException) { return; }
        if (dtos is null) return;

        foreach (var dto in dtos)
        {
            _accounts.Add(new Account
            {
                Name = dto.Name ?? "",
                User = dto.User ?? "",
                Password = Decrypt(dto.PasswordEnc),
                Cid = dto.Cid,
                Tid = string.IsNullOrEmpty(dto.Tid) ? Guid.NewGuid().ToString() : dto.Tid,
                Proxy = dto.Proxy ?? "",
            });
        }
    }

    public void Save()
    {
        var payload = _accounts.Select(a => new AccountDto
        {
            Name = a.Name,
            User = a.User,
            PasswordEnc = Encrypt(a.Password ?? ""),
            Cid = a.Cid,
            Tid = string.IsNullOrEmpty(a.Tid) ? Guid.NewGuid().ToString() : a.Tid,
            Proxy = a.Proxy ?? "",
        }).ToList();

        string? dir = Path.GetDirectoryName(Path.GetFullPath(_path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(_path, JsonSerializer.Serialize(payload, JsonOpts));
    }

    private static string Encrypt(string plaintext)
    {
        byte[] blob = ProtectedData.Protect(
            Encoding.UTF8.GetBytes(plaintext), optionalEntropy: null, DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(blob);
    }

    private static string Decrypt(string? enc)
    {
        if (string.IsNullOrEmpty(enc)) return "";
        try
        {
            byte[] blob = ProtectedData.Unprotect(
                Convert.FromBase64String(enc), optionalEntropy: null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(blob);
        }
        catch
        {
            return "";
        }
    }

    private sealed class AccountDto
    {
        public string? Name { get; set; }
        public string? User { get; set; }
        public string? PasswordEnc { get; set; }
        public int Cid { get; set; }
        public string? Tid { get; set; }
        public string? Proxy { get; set; }
    }
}
