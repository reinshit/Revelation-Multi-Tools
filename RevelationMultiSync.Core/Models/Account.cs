namespace RevelationMultiSync.Core.Models;

/// <summary>One stored login. <see cref="Password"/> is plaintext in memory only;
/// on disk it is DPAPI-encrypted (base64 <c>password_enc</c>) — see <c>IAccountStore</c>.</summary>
public sealed class Account
{
    public string Name { get; set; } = "";
    public string User { get; set; } = "";
    public string Password { get; set; } = "";
    public int Cid { get; set; }
    public string Tid { get; set; } = "";
    public string Proxy { get; set; } = "";
}
