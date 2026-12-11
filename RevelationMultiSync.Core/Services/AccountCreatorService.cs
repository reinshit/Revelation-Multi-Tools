using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using RevelationMultiSync.Core.Models;

namespace RevelationMultiSync.Core.Services;

/// <summary>Zing account creator. Mapped from https://id.zing.vn/v2/register (-> /registerfull):
///   step 1  #regacc_fullname, #regacc_account (+ "Kiểm tra"), #regacc_pwd, #regacc_re_pwd,
///           #dob/#mob/#yob, a required consent checkbox, then the "Tiếp tục" link;
///   step 2  #regacc_phone, then #regBtn ("Đăng ký") which triggers an invisible reCAPTCHA v2.
/// Username availability: GET /checkaccount?ACC=&lt;u&gt; returns JSONP ({"flag":N}) — 1 = free.
/// We drive the real page (Playwright) instead of replaying the POST, so reCAPTCHA stays native;
/// a visible challenge is left for the user to solve (headed). No CAPTCHA solving/bypassing here.</summary>
public sealed class AccountCreatorService : IAccountCreatorService
{
    private const string RegisterUrl = "https://id.zing.vn/v2/register";
    private const string CheckUrl = "https://id.zing.vn/checkaccount";

    private static readonly HttpClient Http = CreateHttp(null);

    // Builds the availability-check client. With a proxy it routes the /checkaccount probe through
    // the SAME proxy as the browser, so the username check and the register come from one IP.
    private static HttpClient CreateHttp(ProxySpec? proxy)
    {
        HttpClient h;
        if (proxy is not null)
        {
            var wp = new WebProxy(proxy.Server);
            if (proxy.HasAuth) wp.Credentials = new NetworkCredential(proxy.Username, proxy.Password ?? "");
            h = new HttpClient(new HttpClientHandler { Proxy = wp, UseProxy = true })
            { Timeout = TimeSpan.FromSeconds(20) };
        }
        else
        {
            h = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        }
        h.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent",
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0 Safari/537.36");
        h.DefaultRequestHeaders.TryAddWithoutValidation("Referer", RegisterUrl);
        return h;
    }

    private static void Emit(Action<string>? cb, string m) => cb?.Invoke(m);

    /// <summary>Raw availability flag (1 = free, other = taken/invalid, -1 = unparseable).</summary>
    public Task<int> CheckFlagAsync(string username, CancellationToken ct = default)
        => CheckFlagAsync(username, Http, ct);

    private static async Task<int> CheckFlagAsync(string username, HttpClient http, CancellationToken ct)
    {
        string url = $"{CheckUrl}?ACC={Uri.EscapeDataString(username)}&t={DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}";
        string body = await http.GetStringAsync(url, ct);
        Match m = Regex.Match(body, "\"flag\"\\s*:\\s*(\\d+)");
        return m.Success ? int.Parse(m.Groups[1].Value) : -1;
    }

    public async Task<bool> CheckUsernameAsync(string username, CancellationToken ct = default)
    {
        try { return await CheckFlagAsync(username, ct) == 1; }
        catch { return false; }
    }

    public async Task<CreateResult> CreateOneAsync(string prefix, int passwordLength, bool headless,
        ProxySpec? proxy = null, Action<string>? onStatus = null, CancellationToken ct = default)
    {
        var res = new CreateResult();

        // route the availability probe through the same proxy as the browser (disposed on exit)
        using HttpClient? ownedHttp = proxy is not null ? CreateHttp(proxy) : null;
        HttpClient checkHttp = ownedHttp ?? Http;

        // 1) find an available username
        string pwd = RegGen.Password(passwordLength);
        string? username = null;
        for (int attempt = 0; attempt < 12 && username is null; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            string cand = RegGen.Username(prefix);
            int flag;
            try { flag = await CheckFlagAsync(cand, checkHttp, ct); }
            catch (Exception e)
            {
                Emit(onStatus, $"[~] availability check failed ({e.Message}); trying '{cand}' anyway");
                username = cand;
                break;
            }
            if (flag == 1) { username = cand; Emit(onStatus, $"[OK] '{cand}' is available"); }
            else Emit(onStatus, $"[~] '{cand}' not available (flag {flag}); regenerating");
        }
        if (username is null) { res.Message = "could not find an available username"; return res; }
        res.Username = username;
        res.Password = pwd;

        // 2) drive the register flow
        string fullName = RegGen.FullName();
        string phone = RegGen.Phone();
        res.Phone = phone;
        (string d, string mo, string y) = RegGen.AdultDob();

        IPlaywright? pw = null;
        IBrowser? browser = null;
        try
        {
            pw = await Microsoft.Playwright.Playwright.CreateAsync();
            var launchOpts = new BrowserTypeLaunchOptions { Headless = headless };
            if (proxy is not null)
            {
                launchOpts.Proxy = new Proxy { Server = proxy.Server, Username = proxy.Username, Password = proxy.Password };
                Emit(onStatus, $"[*] using proxy {proxy.Server}");
            }
            browser = await pw.Chromium.LaunchAsync(launchOpts);
            IBrowserContext bctx = await browser.NewContextAsync(new BrowserNewContextOptions
            {
                ViewportSize = new ViewportSize { Width = 1280, Height = 920 },
            });
            IPage page = await bctx.NewPageAsync();

            Emit(onStatus, "[*] opening register page...");
            await page.GotoAsync(RegisterUrl, new PageGotoOptions
            {
                WaitUntil = WaitUntilState.DOMContentLoaded,
                Timeout = 30000,
            });
            await page.WaitForSelectorAsync("#regacc_account", new PageWaitForSelectorOptions { Timeout = 20000 });

            Emit(onStatus, "[*] filling form...");
            await page.FillAsync("#regacc_fullname", fullName);
            await page.FillAsync("#regacc_account", username);
            await page.FillAsync("#regacc_pwd", pwd);
            await page.FillAsync("#regacc_re_pwd", pwd);
            await TrySelect(page, "#dob", d);
            await TrySelect(page, "#mob", mo);
            await TrySelect(page, "#yob", y);
            await TickConsent(page);

            Emit(onStatus, "[*] step 1 -> Tiếp tục...");
            await ClickVisibleText(page, "Tiếp tục");

            // step 2: phone (appears after continue), then the final register button
            try
            {
                await page.WaitForSelectorAsync("#regacc_phone", new PageWaitForSelectorOptions
                {
                    State = WaitForSelectorState.Visible,
                    Timeout = 12000,
                });
                await page.FillAsync("#regacc_phone", phone);
                Emit(onStatus, "[*] phone filled.");
            }
            catch { Emit(onStatus, "[~] no phone step detected (continuing)."); }
            await TickConsent(page);

            Emit(onStatus, "[*] submitting (reCAPTCHA runs now)...");
            await ClickRegister(page);

            // wait for success or a challenge
            int budget = headless ? 35 : 240;
            if (!headless)
                Emit(onStatus, "[*] if a CAPTCHA shows in the window, solve it — waiting up to 4 min...");
            // Verified live: on success the page hands off OFF id.zing.vn to the VNGGames SSO
            // (id.vnggames.app/login...). On failure / unsolved CAPTCHA it stays on id.zing.vn.
            string finalUrl = page.Url ?? "";
            for (int i = 0; i < budget; i++)
            {
                ct.ThrowIfCancellationRequested();
                finalUrl = page.Url ?? "";
                string u = finalUrl.ToLowerInvariant();
                if (!u.Contains("zing.vn") || u.Contains("vnggames") || u.Contains("success"))
                {
                    res.Success = true;
                    break;
                }
                await Task.Delay(1000, ct);
            }
            res.FinalUrl = finalUrl;
            if (!res.Success)
            {
                string err = await VisibleError(page);
                res.CaptchaBlocked = headless;
                res.Message = !string.IsNullOrEmpty(err)
                    ? err
                    : headless
                        ? "no success (likely a CAPTCHA challenge — turn Headless off for this one)"
                        : "no success before timeout";
            }

            await Task.Delay(1500, ct);
            try { await bctx.CloseAsync(); } catch { }
        }
        catch (OperationCanceledException) { res.Message = "cancelled"; }
        catch (Exception e) { res.Message = e.Message; }
        finally
        {
            try { if (browser is not null) await browser.CloseAsync(); } catch { }
            pw?.Dispose();
        }

        return res;
    }

    private static async Task TrySelect(IPage page, string sel, string value)
    {
        try { await page.SelectOptionAsync(sel, new[] { value }); } catch { }
    }

    // Tick the visible required consent checkbox(es) — the block shown depends on the entered age.
    private static async Task TickConsent(IPage page)
    {
        try
        {
            await page.EvaluateAsync(@"() => {
              const vis = e => !!(e && e.offsetParent !== null);
              document.querySelectorAll('input[type=checkbox]').forEach(c => {
                const id = (c.id || '').toLowerCase();
                const want = c.classList.contains('required') || id.includes('checkall') || id.includes('term');
                if (vis(c) && want && !c.checked) c.click();
              });
            }");
        }
        catch { }
    }

    private static async Task ClickVisibleText(IPage page, string text)
    {
        await page.EvaluateAsync(@"(t) => {
          const vis = e => !!(e && e.offsetParent !== null);
          const el = Array.from(document.querySelectorAll('a,button'))
            .find(x => vis(x) && (x.innerText || '').includes(t));
          if (el) el.click(); else throw new Error('control not found: ' + t);
        }", text);
    }

    private static async Task ClickRegister(IPage page)
    {
        await page.EvaluateAsync(@"() => {
          const vis = e => !!(e && e.offsetParent !== null);
          const b = document.getElementById('regBtn');
          if (b && vis(b)) { b.click(); return; }
          const el = Array.from(document.querySelectorAll('a,button'))
            .find(x => vis(x) && /Đăng\s*ký/.test(x.innerText || ''));
          if (el) el.click(); else throw new Error('register button not found');
        }");
    }

    private static async Task<string> VisibleError(IPage page)
    {
        try
        {
            return await page.EvaluateAsync<string>(@"() => {
              const vis = e => !!(e && e.offsetParent !== null);
              const el = Array.from(document.querySelectorAll('.error,[class*=error],[class*=invalid]'))
                .find(e => vis(e) && (e.innerText || '').trim().length > 0);
              return el ? el.innerText.replace(/\s+/g, ' ').trim().slice(0, 140) : '';
            }");
        }
        catch { return ""; }
    }
}

/// <summary>Random, plausible values for the register form. Names are ASCII (diacritic-free) so they
/// pass the name field; DOB is always adult (16+) to keep the non-guardian flow.</summary>
internal static class RegGen
{
    private static readonly Random R = new();

    private static readonly string[] Sur =
        { "Nguyen", "Tran", "Le", "Pham", "Hoang", "Phan", "Vu", "Dang", "Bui", "Do", "Ho", "Ngo", "Duong", "Ly" };
    private static readonly string[] Mid =
        { "Van", "Thi", "Minh", "Quang", "Gia", "Hoang", "Duc", "Anh", "Ngoc", "Thanh" };
    private static readonly string[] Giv =
        { "An", "Binh", "Cuong", "Dung", "Hung", "Khanh", "Linh", "Nam", "Phuc", "Quan", "Son", "Tuan", "Vinh", "Yen" };

    public static string FullName() => $"{Pick(Sur)} {Pick(Mid)} {Pick(Giv)}";

    public static string Username(string prefix)
    {
        string p = new string((prefix ?? "").ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
        if (p.Length == 0) p = "rev";
        if (p.Length > 10) p = p[..10];
        int digits = Math.Max(4, 12 - p.Length);
        var sb = new StringBuilder(p);
        for (int i = 0; i < digits; i++) sb.Append((char)('0' + R.Next(10)));
        return sb.ToString();
    }

    public static string Password(int len)
    {
        if (len < 8) len = 8;
        if (len > 20) len = 20;
        const string lo = "abcdefghijkmnpqrstuvwxyz", up = "ABCDEFGHJKLMNPQRSTUVWXYZ", di = "23456789";
        string all = lo + up + di;
        var sb = new StringBuilder();
        sb.Append(up[R.Next(up.Length)]);
        sb.Append(lo[R.Next(lo.Length)]);
        sb.Append(di[R.Next(di.Length)]);
        for (int i = 3; i < len; i++) sb.Append(all[R.Next(all.Length)]);
        return Shuffle(sb.ToString());
    }

    // Vietnamese international format, no leading '+' and no separators: "84" country code + a
    // 9-digit mobile number. Per request, fixed "845" head, then 8 random digits -> e.g. 84581937426.
    public static string Phone()
    {
        var sb = new StringBuilder("845");
        for (int i = 0; i < 8; i++) sb.Append((char)('0' + R.Next(10)));
        return sb.ToString();
    }

    public static (string d, string mo, string y) AdultDob()
        => (R.Next(1, 28).ToString(), R.Next(1, 12).ToString(), R.Next(1990, 2004).ToString());

    private static string Pick(string[] a) => a[R.Next(a.Length)];

    private static string Shuffle(string s)
    {
        char[] a = s.ToCharArray();
        for (int i = a.Length - 1; i > 0; i--)
        {
            int j = R.Next(i + 1);
            (a[i], a[j]) = (a[j], a[i]);
        }
        return new string(a);
    }
}
