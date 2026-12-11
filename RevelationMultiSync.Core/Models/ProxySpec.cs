namespace RevelationMultiSync.Core.Models;

/// <summary>A single proxy for the Zing account creator. Accepts the common free-list formats:
///   host:port · host:port:user:pass · user:pass@host:port · scheme://any-of-those
/// scheme defaults to http; socks5/socks4 are passed through to Playwright and HttpClient as-is.</summary>
public sealed class ProxySpec
{
    /// <summary>Full server URL, e.g. "http://1.2.3.4:8080" or "socks5://1.2.3.4:1080".</summary>
    public string Server { get; init; } = "";
    public string? Username { get; init; }
    public string? Password { get; init; }

    public bool HasAuth => !string.IsNullOrEmpty(Username);
    public string Display => HasAuth ? $"{Server} (auth)" : Server;

    /// <summary>Parse one line. Returns null for blank lines, comments (# or //), or garbage.</summary>
    public static ProxySpec? Parse(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        string s = raw.Trim();
        if (s.StartsWith('#') || s.StartsWith("//")) return null;

        string scheme = "http";
        int schemeIdx = s.IndexOf("://", StringComparison.Ordinal);
        if (schemeIdx > 0)
        {
            scheme = s[..schemeIdx].Trim().ToLowerInvariant();
            s = s[(schemeIdx + 3)..];
        }

        string? user = null, pass = null;
        int at = s.LastIndexOf('@');
        if (at >= 0)
        {
            string creds = s[..at];
            s = s[(at + 1)..];
            int c = creds.IndexOf(':');
            if (c >= 0) { user = creds[..c]; pass = creds[(c + 1)..]; }
            else user = creds;
        }

        string[] p = s.Split(':');
        string host, port;
        if (p.Length == 2) { host = p[0]; port = p[1]; }
        else if (p.Length == 4 && user is null) { host = p[0]; port = p[1]; user = p[2]; pass = p[3]; }
        else if (p.Length >= 2) { host = p[0]; port = p[1]; }   // best effort
        else return null;

        host = host.Trim();
        port = port.Trim();
        if (host.Length == 0 || !int.TryParse(port, out int portNum) || portNum is < 1 or > 65535) return null;
        if (scheme is not ("http" or "https" or "socks5" or "socks4" or "socks4a")) scheme = "http";

        return new ProxySpec
        {
            Server = $"{scheme}://{host}:{port}",
            Username = string.IsNullOrEmpty(user) ? null : user,
            Password = pass,
        };
    }

    /// <summary>Parse a multi-line list (one proxy per line); skips blanks, comments and garbage.</summary>
    public static List<ProxySpec> ParseList(string? text)
    {
        var list = new List<ProxySpec>();
        if (string.IsNullOrWhiteSpace(text)) return list;
        foreach (string line in text.Split('\n'))
        {
            ProxySpec? ps = Parse(line);
            if (ps is not null) list.Add(ps);
        }
        return list;
    }
}
