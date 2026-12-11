using RevelationMultiSync.Core.Models;

namespace RevelationMultiSync.Core.Services;

/// <summary>Creates Zing (id.zing.vn) accounts by driving the real registration page with
/// Playwright, so the invisible reCAPTCHA runs natively. It does NOT solve or bypass CAPTCHA —
/// if a challenge appears, the user solves it in the (headed) browser window.</summary>
public interface IAccountCreatorService
{
    /// <summary>True iff the username is free (checkaccount flag == 1). Returns false on any error.</summary>
    Task<bool> CheckUsernameAsync(string username, CancellationToken ct = default);

    /// <summary>Generates an available username + a strong password + random name/phone/DOB, then
    /// drives the register flow. On success the credentials are returned (to be saved to the vault).</summary>
    /// <param name="prefix">Username prefix; random digits are appended to reach a unique name.</param>
    /// <param name="headless">True = silent browser; if a CAPTCHA challenge is required it will stall
    /// (CaptchaBlocked) — re-run with false so the user can solve it.</param>
    /// <param name="proxy">Optional proxy for both the availability check and the browser (null = direct).</param>
    Task<CreateResult> CreateOneAsync(string prefix, int passwordLength, bool headless,
        ProxySpec? proxy = null, Action<string>? onStatus = null, CancellationToken ct = default);
}
