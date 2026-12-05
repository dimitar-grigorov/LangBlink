using Windows.Win32.Foundation;
using Windows.Win32.Networking.WinHttp;
using static Windows.Win32.PInvoke;

namespace AppUpdate;

// GET through WinHTTP on the caller's thread, through the system proxy, without cookies. Redirects are followed here:
// WinHTTP's own policies either refuse plain http altogether or follow it to any host.
public sealed unsafe class WinHttpTransport(string userAgent) : IUpdateTransport
{
    // as many as WinHTTP follows on its own
    const int MaxRedirects = 10;
    // The longest wait for one step (connecting, sending, the headers, a part of the body), within the transfer's limit.
    const int StepMs = 30_000;
    const int BufferBytes = 16 * 1024;
    // 9999-12-31T23:59:59Z, the last second DateTimeOffset holds.
    const long MaxUnixSeconds = 253_402_300_799;

    public TransferResult Get(string url, long maxBytes, TimeSpan limit, BodySink sink, CancelFlag? cancel = null,
        Action<long>? progress = null)
    {
        if (!UpdateSource.IsAllowedUrl(url, localHttp: true))
            throw new ArgumentException("not a URL the protocol allows: " + url, nameof(url));
        ArgumentOutOfRangeException.ThrowIfNegative(maxBytes);
        long deadline = Environment.TickCount64 + (long)limit.TotalMilliseconds;
        // One session for all the hops: a session is the costly part. A redirect between this machine and another
        // host changes the proxy setting, which belongs to the session, so there are at most two.
        void* direct = null, proxied = null;
        try
        {
            for (int redirects = 0; ; redirects++)
            {
                // this machine needs no proxy, and looking for one would ask the network
                bool local = UpdateSource.IsLocalUrl(url);
                void* session = local ? direct : proxied;
                if (session == null)
                {
                    session = WinHttpOpen(userAgent, local ? WINHTTP_ACCESS_TYPE.WINHTTP_ACCESS_TYPE_NO_PROXY
                        : WINHTTP_ACCESS_TYPE.WINHTTP_ACCESS_TYPE_AUTOMATIC_PROXY, null, null, 0);
                    if (session == null)
                        return Network("WinHttpOpen");
                    if (local)
                        direct = session;
                    else
                        proxied = session;
                }
                TransferResult result = Request(session, url, maxBytes, deadline, sink, cancel, progress,
                    out string? location);
                if (location is null)
                    return result;
                string? next = Redirect(url, location);
                if (next is null || !UpdateSource.IsAllowedRedirect(url, next))
                    return TransferResult.Failed(UpdateError.HttpStatus,
                        "a redirect to a URL the protocol does not allow: " + Origin(next ?? location));
                if (redirects == MaxRedirects)
                    return TransferResult.Failed(UpdateError.HttpStatus, "more than " + MaxRedirects + " redirects");
                url = next;
            }
        }
        finally
        {
            if (direct != null)
                WinHttpCloseHandle(direct);
            if (proxied != null)
                WinHttpCloseHandle(proxied);
        }
    }

    // One GET that does not follow a redirect but returns its Location.
    static TransferResult Request(void* session, string url, long maxBytes, long deadline, BodySink sink,
        CancelFlag? cancel, Action<long>? progress, out string? location)
    {
        location = null;
        string host;
        ushort port;
        bool https;
        fixed (char* u = url)
        {
            // a length without a buffer makes WinHttpCrackUrl point into the URL
            var parts = new URL_COMPONENTS { dwStructSize = (uint)sizeof(URL_COMPONENTS), dwHostNameLength = uint.MaxValue };
            if (!WinHttpCrackUrl(u, (uint)url.Length, 0, &parts))
                return Network("WinHttpCrackUrl");
            host = new string(parts.lpszHostName.Value, 0, (int)parts.dwHostNameLength);
            port = parts.nPort;
            https = parts.nScheme == WINHTTP_INTERNET_SCHEME.WINHTTP_INTERNET_SCHEME_HTTPS;
        }

        void* connection = null, request = null;
        try
        {
            connection = WinHttpConnect(session, host, port, 0);
            if (connection == null)
                return Network("WinHttpConnect");
            fixed (char* verb = "GET", target = Target(url))
                request = WinHttpOpenRequest(connection, verb, target, default, default, null,
                    https ? WINHTTP_OPEN_REQUEST_FLAGS.WINHTTP_FLAG_SECURE : 0);
            if (request == null)
                return Network("WinHttpOpenRequest");
            uint disable = WINHTTP_DISABLE_COOKIES | WINHTTP_DISABLE_REDIRECTS;
            if (!WinHttpSetOption(request, WINHTTP_OPTION_DISABLE_FEATURE, &disable, sizeof(uint)))
                return Network("WinHttpSetOption");

            if (Stop(request, deadline, cancel) is { } stopped)
                return stopped;
            if (!WinHttpSendRequest(request, default, 0, null, 0, 0, 0))
                return Network("WinHttpSendRequest");
            if ((stopped = Stop(request, deadline, cancel)) is not null)
                return stopped;
            if (!WinHttpReceiveResponse(request, null))
                return Network("WinHttpReceiveResponse");

            uint status = Number(request, WINHTTP_QUERY_STATUS_CODE);
            if (status is 301 or 302 or 303 or 307 or 308)
            {
                location = Header(request, WINHTTP_QUERY_LOCATION);
                return location is null
                    ? TransferResult.Failed(UpdateError.HttpStatus, "HTTP " + status + " without a Location")
                    : TransferResult.Done;
            }
            if (status != 200)
                return Refused(request, status);

            ulong length = 0;
            uint size = sizeof(ulong);
            bool hasLength = WinHttpQueryHeaders(request, WINHTTP_QUERY_CONTENT_LENGTH | WINHTTP_QUERY_FLAG_NUMBER64, default,
                &length, &size, null);
            if (hasLength && length > (ulong)maxBytes)
                return TransferResult.Failed(UpdateError.TooLarge, length + " bytes");

            byte* buffer = stackalloc byte[BufferBytes];
            long total = 0;
            while (true)
            {
                if ((stopped = Stop(request, deadline, cancel)) is not null)
                    return stopped;
                // WinHttpReadData waits to fill its buffer while bytes keep coming, past any deadline; this waits only
                // for the first of them
                uint ready = 0, got = 0;
                if (!WinHttpQueryDataAvailable(request, &ready))
                    return Network("WinHttpQueryDataAvailable");
                if (ready > 0 && !WinHttpReadData(request, buffer, Math.Min(ready, BufferBytes), &got))
                    return Network("WinHttpReadData");
                if (got == 0)
                    // WinHTTP takes a connection closed early for the end of the body
                    return hasLength && (ulong)total < length
                        ? TransferResult.Failed(UpdateError.Network,
                            "the connection closed after " + total + " of " + length + " bytes")
                        : TransferResult.Done;
                if (got > maxBytes - total)
                    return TransferResult.Failed(UpdateError.TooLarge, "more than " + maxBytes + " bytes");
                total += got;
                if (!sink(new ReadOnlySpan<byte>(buffer, (int)got)))
                    return TransferResult.Failed(UpdateError.WriteFailed);
                progress?.Invoke(total);
            }
        }
        finally
        {
            if (request != null)
                WinHttpCloseHandle(request);
            if (connection != null)
                WinHttpCloseHandle(connection);
        }
    }

    // Cancelled or out of time; otherwise null, after giving the next step what is left of the time.
    static TransferResult? Stop(void* request, long deadline, CancelFlag? cancel)
    {
        if (cancel is { IsSet: true })
            return TransferResult.Failed(UpdateError.Cancelled);
        long left = deadline - Environment.TickCount64;
        if (left <= 0)
            return TransferResult.Failed(UpdateError.Network, "the transfer ran out of time");
        int ms = (int)Math.Min(left, StepMs);
        WinHttpSetTimeouts(request, ms, ms, ms, ms);
        // waiting for the headers has a timeout of its own, 90 s by default
        uint response = (uint)ms;
        WinHttpSetOption(request, WINHTTP_OPTION_RECEIVE_RESPONSE_TIMEOUT, &response, sizeof(uint));
        return null;
    }

    // A 403, 429 or 503 that names a time to wait is a rate limit (UPDATE-PROTOCOL.md, "When to check"); RFC 9110
    // defines Retry-After for 503.
    static TransferResult Refused(void* request, uint status)
    {
        DateTimeOffset? retryAt = status is 403 or 429 or 503
            ? RetryTime(Header(request, WINHTTP_QUERY_RETRY_AFTER), Header(request, WINHTTP_QUERY_CUSTOM, "X-RateLimit-Reset"),
                Win32.UtcNow())
            : null;
        return TransferResult.Failed(retryAt is null ? UpdateError.HttpStatus : UpdateError.RateLimited, "HTTP " + status,
            retryAt);
    }

    static TransferResult Network(string call) => TransferResult.Failed(UpdateError.Network, Win32.Describe(call, Win32.LastError));

    static uint Number(void* request, uint query)
    {
        uint value = 0, size = sizeof(uint);
        return WinHttpQueryHeaders(request, query | WINHTTP_QUERY_FLAG_NUMBER, default, &value, &size, null) ? value : 0;
    }

    // A header of the reply, or null when it has none; name for WINHTTP_QUERY_CUSTOM.
    static string? Header(void* request, uint query, string? name = null)
    {
        fixed (char* n = name)
        {
            uint size = 0;
            if (WinHttpQueryHeaders(request, query, n, null, &size, null) ||
                Win32.LastError != (int)WIN32_ERROR.ERROR_INSUFFICIENT_BUFFER)
                return null;
            var value = new char[size / sizeof(char)];
            fixed (char* v = value)
                if (!WinHttpQueryHeaders(request, query, n, v, &size, null))
                    return null;
            return new string(value, 0, (int)(size / sizeof(char)));
        }
    }

    // The path and query that WinHttpOpenRequest takes; the fragment never leaves the client.
    internal static string Target(string url)
    {
        int authority = url.IndexOf("://", StringComparison.Ordinal) + 3;
        int start = url.AsSpan(authority).IndexOfAny('/', '?', '#');
        if (start < 0)
            return "/";
        ReadOnlySpan<char> target = url.AsSpan(authority + start);
        int fragment = target.IndexOf('#');
        if (fragment >= 0)
            target = target[..fragment];
        return target is ['/', ..] ? target.ToString() : "/" + target.ToString();
    }

    // The URL a Location names, read against the URL that answered (RFC 3986, section 5.2); null when it is empty.
    // Dot segments stay for the server to resolve.
    internal static string? Redirect(string current, string location)
    {
        location = location.Trim();
        if (location.Length == 0)
            return null;
        if (HasScheme(location))
            return location;
        // where the "//" before the host starts
        int authority = current.IndexOf("://", StringComparison.Ordinal) + 1;
        if (location.StartsWith("//", StringComparison.Ordinal))
            return current[..authority] + location;
        int path = current.AsSpan(authority + 2).IndexOfAny('/', '?', '#');
        path = path < 0 ? current.Length : authority + 2 + path;
        if (location[0] == '/')
            return current[..path] + location;
        int fragment = current.IndexOf('#');
        if (location[0] == '#')
            return (fragment < 0 ? current : current[..fragment]) + location;
        int end = current.AsSpan(path).IndexOfAny('?', '#');
        end = end < 0 ? current.Length : path + end;
        if (location[0] == '?')
            return current[..end] + location;
        int slash = current.AsSpan(path, end - path).LastIndexOf('/');
        return slash < 0 ? current[..path] + "/" + location : current[..(path + slash + 1)] + location;
    }

    // A scheme and a colon before any '/', '?' or '#': an absolute URL, whatever the scheme.
    static bool HasScheme(string url)
    {
        if (!char.IsAsciiLetter(url[0]))
            return false;
        foreach (char c in url.AsSpan(1))
        {
            if (c == ':')
                return true;
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('+' or '-' or '.'))
                return false;
        }
        return false;
    }

    // The scheme and host only: a message for the log carries no path or query, which may hold a signed token.
    static string Origin(string url)
    {
        int scheme = url.IndexOf("://", StringComparison.Ordinal);
        int end = scheme < 0 ? -1 : url.AsSpan(scheme + 3).IndexOfAny('/', '?', '#');
        return end < 0 ? url : url[..(scheme + 3 + end)];
    }

    // Retry-After in seconds or as an HTTP date, else X-RateLimit-Reset in Unix seconds (GitHub's form).
    internal static DateTimeOffset? RetryTime(string? retryAfter, string? rateLimitReset, DateTimeOffset now)
    {
        ReadOnlySpan<char> after = retryAfter.AsSpan().Trim(), reset = rateLimitReset.AsSpan().Trim();
        // the schedule waits at most one interval, 60 days at the most, whatever a server names
        if (Seconds(after, out long seconds))
            return now + TimeSpan.FromSeconds(Math.Min(seconds, UpdateSchedule.MaxDays * 86_400L));
        if (TryParseHttpDate(after, out DateTimeOffset date))
            return date;
        if (Seconds(reset, out long unix) && unix <= MaxUnixSeconds)
            return DateTimeOffset.FromUnixTimeSeconds(unix);
        return null;
    }

    // RFC 9110's IMF-fixdate, "Sun, 06 Nov 1994 08:49:37 GMT"; the obsolete forms are not read.
    internal static bool TryParseHttpDate(ReadOnlySpan<char> s, out DateTimeOffset time)
    {
        time = default;
        if (s.Length != 29 || s[3] != ',' || s[4] != ' ' || s[7] != ' ' || s[11] != ' ' || s[16] != ' ' || s[19] != ':' ||
            s[22] != ':' || !s.EndsWith(" GMT", StringComparison.Ordinal))
            return false;
        int month = "JanFebMarAprMayJunJulAugSepOctNovDec".AsSpan().IndexOf(s.Slice(8, 3), StringComparison.Ordinal);
        return month >= 0 && month % 3 == 0 && UpdateManifest.Digits(s.Slice(5, 2), out int day) &&
            UpdateManifest.Digits(s.Slice(12, 4), out int year) && UpdateManifest.Digits(s.Slice(17, 2), out int hour) &&
            UpdateManifest.Digits(s.Slice(20, 2), out int minute) && UpdateManifest.Digits(s.Slice(23, 2), out int second) &&
            UpdateManifest.TryUtc(year, month / 3 + 1, day, hour, minute, second, out time);
    }

    // 1 to 18 ASCII digits, so the value fits a long.
    static bool Seconds(ReadOnlySpan<char> s, out long value)
    {
        value = 0;
        if (s.IsEmpty || s.Length > 18)
            return false;
        foreach (char c in s)
        {
            if (!char.IsAsciiDigit(c))
                return false;
            value = value * 10 + (c - '0');
        }
        return true;
    }
}
