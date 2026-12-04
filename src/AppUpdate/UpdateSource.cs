namespace AppUpdate;

// Where an app's manifest is: a fixed URL that always answers with the latest stable release.
public sealed class UpdateSource
{
    UpdateSource(string manifestUrl)
    {
        ManifestUrl = manifestUrl;
        IsLocal = IsLocalUrl(manifestUrl);
    }

    public string ManifestUrl { get; }
    // The manifest is on this machine, as a test server's: only then may its URLs use plain http to this machine.
    public bool IsLocal { get; }

    // A public GitHub repository, through a release download rather than the API (UPDATE-PROTOCOL.md, "Why a manifest").
    public static UpdateSource GitHub(string owner, string repo) =>
        IsGitHubName(owner) && IsGitHubName(repo)
            ? new($"https://github.com/{owner}/{repo}/releases/latest/download/update.json")
            : throw new ArgumentException("not a GitHub owner and repository: " + owner + "/" + repo);

    // Any https URL, or plain http to this machine for tests; null for anything else.
    public static UpdateSource? Url(string url) => IsAllowedUrl(url, localHttp: true) ? new(url) : null;

    // The rule for every URL of the protocol: https, and plain http to this machine where localHttp says so, which
    // is for the app's own URL and for what a manifest on this machine names.
    internal static bool IsAllowedUrl(string? url, bool localHttp) =>
        TryHost(url, out bool https, out ReadOnlySpan<char> host) && (https || (localHttp && IsThisMachine(host)));

    // A redirect goes to plain http only from a URL on this machine: no other host may point the client at a
    // service of the user's machine.
    internal static bool IsAllowedRedirect(string from, string to) => IsAllowedUrl(to, IsLocalUrl(from));

    internal static bool IsLocalUrl(string url) => TryHost(url, out _, out ReadOnlySpan<char> host) && IsThisMachine(host);

    static bool IsThisMachine(ReadOnlySpan<char> host) =>
        host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || host is "127.0.0.1" or "[::1]";

    // The host of an http or https URL. Printable ASCII and no user name before the host, so that
    // "http://127.0.0.1@example.com" cannot pass for this machine and the host a link shows is the one it opens.
    static bool TryHost(string? url, out bool https, out ReadOnlySpan<char> host)
    {
        https = false;
        host = default;
        if (url is null)
            return false;
        https = url.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        if (!https && !url.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            return false;
        foreach (char c in url)
            if (c is <= ' ' or >= '\x7f' or '\\')
                return false;

        ReadOnlySpan<char> authority = url.AsSpan(https ? "https://".Length : "http://".Length);
        int end = authority.IndexOfAny('/', '?', '#');
        if (end >= 0)
            authority = authority[..end];
        if (authority.Contains('@'))
            return false;
        // An IPv6 host is in brackets; a port follows the host after a colon.
        int hostEnd = authority.StartsWith('[') ? authority.IndexOf(']') + 1 : authority.IndexOf(':');
        if (hostEnd < 0)
            hostEnd = authority.Length;
        host = authority[..hostEnd];
        ReadOnlySpan<char> port = authority[hostEnd..];
        bool portOk = port.IsEmpty || (port is [':', _, ..] && !port[1..].ContainsAnyExceptInRange('0', '9'));
        return !host.IsEmpty && portOk;
    }

    // Letters, digits, '-', '_' and '.', so a name cannot add a path segment or a query to the URL.
    static bool IsGitHubName(string? name)
    {
        if (string.IsNullOrEmpty(name) || name is "." or "..")
            return false;
        foreach (char c in name)
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.'))
                return false;
        return true;
    }
}
