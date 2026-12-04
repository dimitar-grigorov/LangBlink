using System.Runtime.InteropServices;

namespace AppUpdate;

public enum CheckStatus
{
    UpToDate,
    // A newer version; CheckResult.Asset is null when only its page can be offered.
    Available,
    Failed,
}

// Why a check or a download failed. The app turns it into its own text; Detail is for the log.
public enum UpdateError
{
    None,
    // No reply: name resolution, connection, TLS, proxy or timeout.
    Network,
    // A status other than 200 that names no time to wait, or a redirect to a URL the protocol does not allow.
    HttpStatus,
    // HTTP 403 or 429 with a time to wait in RetryAt.
    RateLimited,
    // A manifest over 64 KB.
    TooLarge,
    // Not a JSON object: a portal's login page, a cut-off reply.
    NotJson,
    // A field missing or not in its documented form; Detail names it.
    InvalidManifest,
    // The manifest of another app; Detail names it.
    WrongApp,
    // The caller set the cancel flag.
    Cancelled,
    // <exe>.new cannot be created beside the exe (Program Files): install nothing and offer the release's page.
    NoWriteAccess,
    // <exe>.new could not be written: a full disk, a file in use.
    WriteFailed,
    // The download is longer or shorter than the manifest's size.
    SizeMismatch,
    // The download's SHA-256 is not the manifest's.
    HashMismatch,
}

// What a check found, one of the three statuses with the data that belongs to it.
public sealed class CheckResult
{
    CheckResult(CheckStatus status, UpdateManifest? manifest, UpdateAsset? asset, UpdateError error, string? detail,
        DateTimeOffset? retryAt)
    {
        Status = status;
        Manifest = manifest;
        Asset = asset;
        Error = error;
        Detail = detail;
        RetryAt = retryAt;
    }

    public CheckStatus Status { get; }
    // The manifest that was read; null when the check failed.
    public UpdateManifest? Manifest { get; }
    // Available: the file this client installs. Null under a newer protocol or when no asset fits this machine.
    public UpdateAsset? Asset { get; }
    public UpdateError Error { get; }
    // Failed: the field, the status code or the system's message, in English.
    public string? Detail { get; }
    // RateLimited: when the server takes the next request.
    public DateTimeOffset? RetryAt { get; }

    // "What a check decides" from the manifest's bytes. The asset must match kind and, unless given, the running
    // process's operating system and architecture.
    public static CheckResult FromManifest(ReadOnlySpan<byte> utf8, string app, AppVersion running, string kind = "exe",
        string? os = null, string? arch = null)
    {
        UpdateManifest? manifest = UpdateManifest.Parse(utf8, app, out UpdateError error, out string? detail);
        if (manifest is null)
            return Failed(error, detail);
        if (manifest.Version <= running)
            return new(CheckStatus.UpToDate, manifest, null, UpdateError.None, null, null);
        os ??= ProcessOs();
        arch ??= ArchName(RuntimeInformation.ProcessArchitecture);
        return new(CheckStatus.Available, manifest, manifest.Find(kind, os, arch), UpdateError.None, null, null);
    }

    internal static CheckResult Failed(UpdateError error, string? detail = null, DateTimeOffset? retryAt = null) =>
        new(CheckStatus.Failed, null, null, error, detail, retryAt);

    // The protocol's names; anything else matches no asset.
    internal static string ProcessOs() => OperatingSystem.IsWindows() ? "windows" : "";

    // The process's, not the machine's: an x64 exe under emulation on ARM64 is replaced by an x64 exe.
    internal static string ArchName(Architecture architecture) => architecture switch
    {
        Architecture.X64 => "x64",
        Architecture.Arm64 => "arm64",
        Architecture.X86 => "x86",
        _ => "",
    };
}
