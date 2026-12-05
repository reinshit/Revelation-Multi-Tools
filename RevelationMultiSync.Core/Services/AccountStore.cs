using RevelationMultiSync.Core.Models;

namespace RevelationMultiSync.Core.Services;

// TRACK 1c — port of autosync/accounts.py.
// On disk: JSON list of { name, user, password_enc (base64 DPAPI blob), cid, tid, proxy }.
// Encrypt/decrypt via System.Security.Cryptography.ProtectedData (DataProtectionScope.CurrentUser)
//   -> add the "System.Security.Cryptography.ProtectedData" NuGet package to the Core .csproj.
// MUST read the existing accounts.dat format (migration). Bad decrypt => empty password, no crash.
public sealed class AccountStore : IAccountStore
{
    private readonly string _path;

    public AccountStore(string? path = null)
        => _path = path ?? "accounts.dat";

    public IReadOnlyList<Account> List() => throw new NotImplementedException();
    public Account? Get(string name) => throw new NotImplementedException();
    public void Add(Account account) => throw new NotImplementedException();
    public void Update(string name, Account updated) => throw new NotImplementedException();
    public bool Delete(string name) => throw new NotImplementedException();
    public void Load() => throw new NotImplementedException();
    public void Save() => throw new NotImplementedException();
}
