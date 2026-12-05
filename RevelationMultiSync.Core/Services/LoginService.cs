using System.Diagnostics;
using System.Text.Json;
using Microsoft.Playwright;
using RevelationMultiSync.Core.Models;

namespace RevelationMultiSync.Core.Services;

// Phase 5 — port of autosync/login/__init__.py + _playwright.py. See ILoginService.
public sealed class LoginService : ILoginService
{
    private const int DefaultWait = 45;  // seconds to wait for the OAuth URL capture

    // Zing field is input#u, password input#p, submit is a LINK (a#login-btn), not a <button>.
    private static readonly string[] EmailSelectors =
        { "input[name=u]", "input[name=e]", "input[type=email]", "input#u",
          "input[type=text].form-control", "input[name=email]", "#email" };
    private static readonly string[] PassSelectors =
        { "input[name=p]", "input[type=password]", "input#p", "input[name=password]", "#password" };
    private static readonly string[] SubmitSelectors =
        { "#login-btn", "a#login-btn", "a.btn-primary", "button[type=submit]", "button:has-text('Login')" };
    private static readonly string[] DoneHints = { "pc_default_callback", "127.0.0.1", "callback" };

    private readonly IInjectorService _injector;
    private readonly string _oauthHookDll;
    private readonly ISettingsService _settings;   // game path is a setting
    private readonly string _configPath;    // revlogin_config.json (click calibration)
    private readonly string _profilesDir;   // login_profiles/<name>

    public LoginService(IInjectorService injector, string oauthHookDllPath,
        ISettingsService settings, string configPath, string profilesDir)
    {
        _injector = injector;
        _oauthHookDll = oauthHookDllPath;
        _settings = settings;
        _configPath = configPath;
        _profilesDir = profilesDir;
    }

    private static void Emit(Action<string>? onStatus, string msg) => onStatus?.Invoke(msg);

    public async Task<bool> LoginAccountAsync(Account account, string window = "hidden", string method = "zing",
        string? gamePath = null, double clickDelay = 9.0, Action<string>? onStatus = null,
        CancellationToken ct = default)
    {
        string game = gamePath ?? _settings.Settings.GamePath;
        if (!File.Exists(game)) { Emit(onStatus, $"[!!] game not found: {game}"); return false; }
        if (!File.Exists(_oauthHookDll)) { Emit(onStatus, $"[!!] oauth_hook.dll not found: {_oauthHookDll}"); return false; }

        int cid = account.Cid;
        string name = string.IsNullOrEmpty(account.Name) ? $"client_{cid}" : account.Name;
        string tid = account.Tid;
        if (string.IsNullOrEmpty(tid)) { Emit(onStatus, $"[!!] account '{name}' has no tid."); return false; }

        string hookDir = Path.Combine(Path.GetTempPath(), "revlogin_hook");
        Directory.CreateDirectory(hookDir);
        string urlFile = Path.Combine(hookDir, $"oauth_url_{cid}_{Guid.NewGuid():N}.txt");
        try { File.Delete(urlFile); } catch { }

        var psi = new ProcessStartInfo
        {
            FileName = game,
            WorkingDirectory = Path.GetDirectoryName(game) ?? ".",
            UseShellExecute = false,
        };
        psi.ArgumentList.Add("");
        psi.ArgumentList.Add("--tid");
        psi.ArgumentList.Add(tid);
        psi.ArgumentList.Add("--cid");
        psi.ArgumentList.Add($"client_{cid}");
        psi.Environment["REVLOGIN_SUPPRESS"] = "1";
        psi.Environment["REVLOGIN_METHOD"] = method;
        psi.Environment["REVLOGIN_URLFILE"] = urlFile;

        Emit(onStatus, $"[*] launching {name} (--cid client_{cid})...");
        Process proc;
        try { proc = Process.Start(psi) ?? throw new InvalidOperationException("Process.Start returned null"); }
        catch (Exception e) { Emit(onStatus, $"[!!] launch failed: {e.Message}"); return false; }

        Emit(onStatus, $"[*] pid {proc.Id}; injecting hook (suppress=on)...");
        await Task.Delay(1500, ct);
        try { InjectWithRetry(proc.Id); Emit(onStatus, "[OK] hook injected"); }
        catch (Exception e) { Emit(onStatus, $"[!!] inject failed: {e.Message}"); return false; }

        AutoClickMethod(proc.Id, method, clickDelay, onStatus);

        Emit(onStatus, "[*] waiting for the game to open login (URL capture)...");
        string? captured = null;
        for (int i = 0; i < DefaultWait; i++)
        {
            if (File.Exists(urlFile))
            {
                try { captured = File.ReadAllText(urlFile).Trim(); } catch { captured = null; }
                if (!string.IsNullOrEmpty(captured)) break;
            }
            if (i == 10)
                Emit(onStatus, $"    (if the game is at the login screen, click the {method} option once)");
            await Task.Delay(1000, ct);
        }

        string? url = (captured is not null && captured.Contains($"/oauth/{method}")) ? captured : null;
        if (url is null)
        {
            Emit(onStatus, $"[!!] no {method}-login URL captured in {DefaultWait}s. Click the {method} option in-game, then retry.");
            Cleanup(urlFile);
            return false;
        }

        Emit(onStatus, $"[*] captured; logging in {name} via /oauth/{method}...");
        string profileDir = Path.Combine(_profilesDir, name);
        try
        {
            await PlaywrightLoginAsync(url, account.User, account.Password, profileDir, window, onStatus);
        }
        catch (Exception e)
        {
            Emit(onStatus, $"[!!] login failed: {e.Message}");
            return false;
        }
        finally
        {
            Cleanup(urlFile);
        }

        Emit(onStatus, $"[OK] login flow complete for {name}.");
        return true;
    }

    private void InjectWithRetry(int pid, int tries = 6)
    {
        Exception? last = null;
        for (int i = 0; i < tries; i++)
        {
            try { _injector.Inject(pid, _oauthHookDll); return; }
            catch (Exception e) { last = e; Thread.Sleep(500); }
        }
        throw last ?? new InjectionException("inject failed");
    }

    private void AutoClickMethod(int pid, string method, double delay, Action<string>? onStatus)
    {
        List<(double Fx, double Fy)>? seq = LoadSequence(method);
        if (seq is null)
        {
            Emit(onStatus, $"[*] now click  More -> Login by {method}  in the game yourself; it will capture and continue.");
            return;
        }
        nint hwnd = 0;
        for (int i = 0; i < 15; i++)
        {
            hwnd = GameInput.FindMainWindow(pid);
            if (hwnd != 0) break;
            Thread.Sleep(1000);
        }
        if (hwnd == 0)
        {
            Emit(onStatus, "[*] game window not found; click the button manually.");
            return;
        }
        Emit(onStatus, $"[*] waiting {delay:0}s for the login screen, then clicking {method} ({seq.Count} step(s))...");
        Thread.Sleep((int)(delay * 1000));
        for (int i = 0; i < seq.Count; i++)
        {
            var (x, y) = GameInput.ClickFraction(hwnd, seq[i].Fx, seq[i].Fy);
            Emit(onStatus, $"[OK] click {i + 1}/{seq.Count} at screen ({x},{y})");
            if (i < seq.Count - 1) Thread.Sleep(1500);
        }
    }

    private List<(double Fx, double Fy)>? LoadSequence(string method)
    {
        try
        {
            if (!File.Exists(_configPath)) return null;
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(_configPath));
            JsonElement root = doc.RootElement;
            if (root.TryGetProperty($"{method}_sequence", out JsonElement seq) && seq.ValueKind == JsonValueKind.Array)
            {
                var list = new List<(double, double)>();
                foreach (JsonElement item in seq.EnumerateArray())
                    list.Add((item.GetProperty("fx").GetDouble(), item.GetProperty("fy").GetDouble()));
                return list.Count > 0 ? list : null;
            }
            if (root.TryGetProperty($"{method}_button", out JsonElement b) && b.ValueKind == JsonValueKind.Object)
                return new List<(double, double)> { (b.GetProperty("fx").GetDouble(), b.GetProperty("fy").GetDouble()) };
        }
        catch { }
        return null;
    }

    private static async Task PlaywrightLoginAsync(string url, string user, string password,
        string profileDir, string visibility, Action<string>? onStatus)
    {
        Directory.CreateDirectory(profileDir);

        var options = new BrowserTypeLaunchPersistentContextOptions();
        if (visibility == "headless")
        {
            options.Headless = true;
        }
        else if (visibility == "hidden")
        {
            options.Headless = false;
            options.Args = new[] { "--window-position=-32000,-32000", "--window-size=1280,900" };
        }
        else
        {
            options.Headless = false;
        }

        using IPlaywright playwright = await Microsoft.Playwright.Playwright.CreateAsync();
        IBrowserContext ctx = await playwright.Chromium.LaunchPersistentContextAsync(profileDir, options);
        IPage page = ctx.Pages.Count > 0 ? ctx.Pages[0] : await ctx.NewPageAsync();

        bool handoff = false;
        ctx.Request += (_, req) =>
        {
            string u = req.Url ?? "";
            if (u.Contains("127.0.0.1") || u.Contains("localhost")) handoff = true;
        };

        Emit(onStatus, "[*] opening OAuth URL...");
        await page.GotoAsync(url, new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });

        await Task.Delay(1500);
        IElementHandle? email = await FirstSelector(page, EmailSelectors);
        IElementHandle? pass = await FirstSelector(page, PassSelectors);
        if (email is null || pass is null)
        {
            Emit(onStatus, "[!] could not find login fields — the page layout may have changed.");
        }
        else
        {
            await email.FillAsync(user ?? "");
            await pass.FillAsync(password ?? "");
            IElementHandle? submit = await FirstSelector(page, SubmitSelectors);
            if (submit is not null) await submit.ClickAsync();
            else await page.Keyboard.PressAsync("Enter");
            Emit(onStatus, "[*] submitted; reCAPTCHA v3 scores this invisibly...");
        }

        Emit(onStatus, "[*] completing login (up to 15s), then closing the browser...");
        bool ok = false;
        for (int i = 0; i < 15; i++)
        {
            string cur = (page.Url ?? "").ToLowerInvariant();
            if (handoff || DoneHints.Any(h => cur.Contains(h))) { ok = true; break; }
            await Task.Delay(1000);
        }
        await Task.Delay(3000);  // let the game pick up the session
        try { await ctx.CloseAsync(); } catch { }

        Emit(onStatus, ok
            ? "[OK] handoff seen; browser closed. The game should be at Start."
            : "[~] credentials submitted; no explicit handoff (normal for Zing). If the game shows Start, login worked.");
    }

    private static async Task<IElementHandle?> FirstSelector(IPage page, string[] kinds)
    {
        foreach (string sel in kinds)
        {
            try
            {
                IElementHandle? el = await page.QuerySelectorAsync(sel);
                if (el is not null) return el;
            }
            catch { }
        }
        return null;
    }

    private static void Cleanup(string urlFile)
    {
        try { File.Delete(urlFile); } catch { }
    }
}
