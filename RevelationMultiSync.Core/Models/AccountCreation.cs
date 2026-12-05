namespace RevelationMultiSync.Core.Models;

/// <summary>Outcome of one Zing account-creation attempt (see IAccountCreatorService).
/// <see cref="Password"/> is plaintext in memory only — it is handed to the DPAPI vault.</summary>
public sealed class CreateResult
{
    public bool Success { get; set; }

    /// <summary>True when headless and the attempt stalled (most often an unsolved reCAPTCHA
    /// challenge, which cannot be solved in a headless window — re-run with Headless off).</summary>
    public bool CaptchaBlocked { get; set; }

    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Message { get; set; } = "";
    public string FinalUrl { get; set; } = "";
}
