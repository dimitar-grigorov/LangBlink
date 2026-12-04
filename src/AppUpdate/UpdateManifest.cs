using System.Text.Json;

namespace AppUpdate;

// One file of a release.
public sealed class UpdateAsset
{
    internal UpdateAsset(string kind, string os, string arch, string url, long size, string sha256)
    {
        Kind = kind;
        Os = os;
        Arch = arch;
        Url = url;
        Size = size;
        Sha256 = sha256;
    }

    // exe, setup or archive; values this client does not know are kept, they just match nothing.
    public string Kind { get; }
    public string Os { get; }
    public string Arch { get; }
    public string Url { get; }
    public long Size { get; }
    // 64 lower-case hex digits.
    public string Sha256 { get; }
}

// update.json, read by the field rules of UPDATE-PROTOCOL.md.
public sealed class UpdateManifest
{
    internal const int SupportedProtocol = 1;
    internal const int MaxBytes = 64 * 1024;
    internal const int MaxNotes = 2000;

    // A duplicate field is refused: two readers that kept different copies would disagree about the release.
    static readonly JsonDocumentOptions Options = new() { AllowDuplicateProperties = false };

    UpdateManifest(int protocol, string app, AppVersion version, DateTimeOffset? published, string? page, string? notes,
        UpdateAsset[] assets)
    {
        Protocol = protocol;
        App = app;
        Version = version;
        Published = published;
        Page = page;
        Notes = notes;
        this.assets = assets;
    }

    readonly UpdateAsset[] assets;

    public int Protocol { get; }
    public string App { get; }
    public AppVersion Version { get; }
    public DateTimeOffset? Published { get; }
    // The release's page for people; null when the manifest names none.
    public string? Page { get; }
    // Plain text, shown as it is, never as markup.
    public string? Notes { get; }
    // Empty under a newer protocol, whose assets this client does not read.
    public IReadOnlyList<UpdateAsset> Assets => assets;

    // The first asset of this kind for this operating system and architecture.
    internal UpdateAsset? Find(string kind, string os, string arch)
    {
        foreach (UpdateAsset a in assets)
            if (a.Kind == kind && a.Os == os && a.Arch == arch)
                return a;
        return null;
    }

    // Null when the manifest is rejected; error and detail then say why. localHttp: the manifest came from this
    // machine, so its URLs may be plain http to this machine.
    internal static UpdateManifest? Parse(ReadOnlyMemory<byte> utf8, string app, out UpdateError error, out string? detail,
        bool localHttp = false)
    {
        error = UpdateError.None;
        detail = null;
        if (utf8.Length > MaxBytes)
        {
            error = UpdateError.TooLarge;
            detail = utf8.Length + " bytes";
            return null;
        }
        // RFC 8259 lets a reader skip a byte order mark; JsonDocument does that for streams only.
        if (utf8.Span is [0xEF, 0xBB, 0xBF, ..])
            utf8 = utf8[3..];
        try
        {
            using JsonDocument json = JsonDocument.Parse(utf8, Options);
            if (json.RootElement.ValueKind != JsonValueKind.Object)
                throw new Rejected(UpdateError.NotJson, "not a JSON object");
            return Read(json.RootElement, app, localHttp);
        }
        catch (JsonException e)
        {
            error = UpdateError.NotJson;
            detail = e.Message;
        }
        catch (Rejected e)
        {
            error = e.Error;
            detail = e.Message;
        }
        return null;
    }

    // The checks run in the order of "What a check decides": the app, then the protocol.
    static UpdateManifest Read(JsonElement root, string app, bool localHttp)
    {
        string id = Text(root, "app", required: true)!;
        if (id != app)
            throw new Rejected(UpdateError.WrongApp, id);
        JsonElement p = Field(root, "protocol");
        if (p.ValueKind != JsonValueKind.Number || !p.TryGetInt32(out int protocol) || protocol < 1)
            throw Invalid("protocol");
        if (!AppVersion.TryParse(Text(root, "version", required: true), out AppVersion version))
            throw Invalid("version");
        string? page = Text(root, "page");
        if (page is not null && !UpdateSource.IsAllowedUrl(page, localHttp))
            throw Invalid("page");
        // A newer protocol may change any other field: the client offers the page and installs nothing.
        if (protocol > SupportedProtocol)
            return new UpdateManifest(protocol, id, version, null, page, null, []);

        string? time = Text(root, "published");
        DateTimeOffset? published = null;
        if (time is not null)
            published = TryParseUtc(time, out DateTimeOffset t) ? t : throw Invalid("published");
        string? notes = Text(root, "notes");
        if (notes is { Length: > MaxNotes })
            throw Invalid("notes");
        return new UpdateManifest(protocol, id, version, published, page, notes, ReadAssets(root, localHttp));
    }

    static UpdateAsset[] ReadAssets(JsonElement root, bool localHttp)
    {
        JsonElement list = Field(root, "assets");
        if (list.ValueKind == JsonValueKind.Undefined)
            return [];
        if (list.ValueKind != JsonValueKind.Array)
            throw Invalid("assets");
        var assets = new UpdateAsset[list.GetArrayLength()];
        for (int i = 0; i < assets.Length; i++)
        {
            JsonElement a = list[i];
            string at = "assets[" + i + "]";
            if (a.ValueKind != JsonValueKind.Object)
                throw Invalid(at);
            string kind = Text(a, "kind", required: true, at)!, os = Text(a, "os", required: true, at)!;
            string arch = Text(a, "arch", required: true, at)!, url = Text(a, "url", required: true, at)!;
            if (!UpdateSource.IsAllowedUrl(url, localHttp))
                throw Invalid(at + ".url");
            JsonElement s = Field(a, "size");
            if (s.ValueKind != JsonValueKind.Number || !s.TryGetInt64(out long size) || size < 1)
                throw Invalid(at + ".size");
            string sha256 = Text(a, "sha256", required: true, at)!;
            if (sha256.Length != 64 || sha256.AsSpan().ContainsAnyExcept("0123456789abcdef"))
                throw Invalid(at + ".sha256");
            assets[i] = new UpdateAsset(kind, os, arch, url, size, sha256);
        }
        return assets;
    }

    // A field that is missing or null reads as Undefined: both mean "not given".
    static JsonElement Field(JsonElement o, string name) =>
        o.TryGetProperty(name, out JsonElement v) && v.ValueKind != JsonValueKind.Null ? v : default;

    // A string field; a required one must not be empty. at names the asset the field belongs to.
    static string? Text(JsonElement o, string name, bool required = false, string? at = null)
    {
        JsonElement v = Field(o, name);
        if (v.ValueKind == JsonValueKind.Undefined && !required)
            return null;
        if (v.ValueKind == JsonValueKind.String)
        {
            try
            {
                string s = v.GetString()!;
                if (s.Length > 0 || !required)
                    return s;
            }
            catch (InvalidOperationException)
            {
                // invalid UTF-8, or an escaped lone surrogate
            }
        }
        throw Invalid(at is null ? name : at + "." + name);
    }

    // The protocol's UTC form only, 2026-12-20T09:30:00Z. JsonElement.TryGetDateTimeOffset also reads a local time,
    // which brought TimeZoneInfo and about 210 KB into a NativeAOT exe (2026-12-04).
    internal static bool TryParseUtc(ReadOnlySpan<char> s, out DateTimeOffset time)
    {
        time = default;
        return s.Length == 20 && s[4] == '-' && s[7] == '-' && s[10] == 'T' && s[13] == ':' && s[16] == ':' && s[19] == 'Z' &&
            Digits(s[..4], out int year) && Digits(s[5..7], out int month) && Digits(s[8..10], out int day) &&
            Digits(s[11..13], out int hour) && Digits(s[14..16], out int minute) && Digits(s[17..19], out int second) &&
            TryUtc(year, month, day, hour, minute, second, out time);
    }

    // False for a time that does not exist. A date-only DateTime plus ticks keeps the leap-second code of the other
    // constructors out.
    internal static bool TryUtc(int year, int month, int day, int hour, int minute, int second, out DateTimeOffset time)
    {
        time = default;
        if (year is < 1 or > 9999 || month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month) ||
            hour > 23 || minute > 59 || second > 59)
            return false;
        long ticks = new DateTime(year, month, day).Ticks + hour * TimeSpan.TicksPerHour + minute * TimeSpan.TicksPerMinute +
            second * TimeSpan.TicksPerSecond;
        time = new DateTimeOffset(ticks, TimeSpan.Zero);
        return true;
    }

    // ASCII digits only; at most 9 of them, so the value cannot overflow.
    internal static bool Digits(ReadOnlySpan<char> s, out int value)
    {
        value = 0;
        if (s.IsEmpty || s.Length > 9)
            return false;
        foreach (char c in s)
        {
            if (!char.IsAsciiDigit(c))
                return false;
            value = value * 10 + (c - '0');
        }
        return true;
    }

    static Rejected Invalid(string field) => new(UpdateError.InvalidManifest, field);

    // Ends the reading at the first broken rule; the message names the field.
    sealed class Rejected(UpdateError error, string detail) : Exception(detail)
    {
        public UpdateError Error => error;
    }
}
