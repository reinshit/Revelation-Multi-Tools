using RevelationMultiSync.Core.Models;

namespace RevelationMultiSync.Core.Services;

/// <summary>Phase 5 — per-account auto-login for the Revelation PC client
/// (port of autosync/login). Launches the game with the browser suppressed, injects the
/// OAuth-capture hook, auto-clicks the login method, and drives the Playwright login.</summary>
public interface ILoginService
{
    /// <param name="window">"show" | "hidden" (headed off-screen, best reCAPTCHA) | "headless".</param>
    /// <param name="onStatus">progress callback (also goes to the log).</param>
    /// <returns>True once credentials were submitted / the browser closed cleanly.</returns>
    Task<bool> LoginAccountAsync(Account account, string window = "hidden", string method = "zing",
        string? gamePath = null, double clickDelay = 9.0, Action<string>? onStatus = null,
        CancellationToken ct = default);
}
