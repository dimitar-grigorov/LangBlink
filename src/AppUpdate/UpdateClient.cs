using Windows.Win32.Foundation;
using Windows.Win32.Storage.FileSystem;
using static Windows.Win32.PInvoke;

namespace AppUpdate;

// Checks for a newer release of one app and downloads it (UPDATE-PROTOCOL.md, "The client"). Every call is
// synchronous: an app with a window makes it on a worker thread, a console tool inline.
public sealed unsafe class UpdateClient
{
    // The largest download a manifest may ask for unless the app says otherwise.
    public const long DefaultMaxDownloadBytes = 100 * 1024 * 1024;

    static readonly TimeSpan CheckLimit = TimeSpan.FromSeconds(30), DownloadLimit = TimeSpan.FromMinutes(10);

    readonly string app, page;
    readonly AppVersion version;
    readonly UpdateSource source;
    readonly IUpdateTransport transport;
    readonly long maxDownloadBytes;

    // app is the manifest's id; with version it makes the User-Agent. page is the app's own releases page, which a
    // check offers when the manifest names none. maxDownloadBytes caps the size a manifest may declare for a file.
    public UpdateClient(string app, AppVersion version, UpdateSource source, string page, IUpdateTransport? transport = null,
        long maxDownloadBytes = DefaultMaxDownloadBytes)
    {
        ArgumentException.ThrowIfNullOrEmpty(app);
        ArgumentNullException.ThrowIfNull(source);
        if (!UpdateSource.IsAllowedUrl(page, source.IsLocal))
            throw new ArgumentException("not a URL the protocol allows: " + page, nameof(page));
        ArgumentOutOfRangeException.ThrowIfLessThan(maxDownloadBytes, 1);
        this.app = app;
        this.page = page;
        this.version = version;
        this.source = source;
        this.transport = transport ?? new WinHttpTransport(app + "/" + version);
        this.maxDownloadBytes = maxDownloadBytes;
    }

    // Reads the manifest and decides as CheckResult.FromManifest does, for an exe of this process's architecture.
    public CheckResult Check(CancelFlag? cancel = null)
    {
        var body = new byte[UpdateManifest.MaxBytes];
        int length = 0;
        TransferResult result = transport.Get(source.ManifestUrl, body.Length, CheckLimit, data =>
        {
            if (data.Length > body.Length - length)
                return false;
            data.CopyTo(body.AsSpan(length));
            length += data.Length;
            return true;
        }, cancel);
        return result.Succeeded
            ? CheckResult.FromManifest(body.AsMemory(0, length), app, version, page: page, localHttp: source.IsLocal)
            : CheckResult.Failed(result.Error, result.Detail, result.RetryAt);
    }

    // Downloads asset beside exePath into <exe>.new through one handle, computing SHA-256 while writing, and keeps the
    // file only when its size and SHA-256 match; ExeSwap.Apply then moves it in. progress gets the bytes so far. An
    // asset over the cap is TooLarge, with no request and no file.
    public TransferResult Download(UpdateAsset asset, string exePath, CancelFlag? cancel = null, Action<long>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(asset);
        if (asset.Size > maxDownloadBytes)
            return TransferResult.Failed(UpdateError.TooLarge,
                "the manifest says " + asset.Size + " bytes, the most this client takes is " + maxDownloadBytes);
        string path = exePath + ".new";
        // A leftover, read-only too, must not pass for a folder that cannot be written.
        SetFileAttributes(path, FILE_FLAGS_AND_ATTRIBUTES.FILE_ATTRIBUTE_NORMAL);
        DeleteFile(path);
        // no sharing: a second instance can neither write into it nor clean it up meanwhile
        HANDLE file = CreateFile(path, (uint)FILE_ACCESS_RIGHTS.FILE_GENERIC_WRITE, FILE_SHARE_MODE.FILE_SHARE_NONE, null,
            FILE_CREATION_DISPOSITION.CREATE_ALWAYS, FILE_FLAGS_AND_ATTRIBUTES.FILE_ATTRIBUTE_NORMAL, default);
        if (file == HANDLE.INVALID_HANDLE_VALUE)
        {
            int error = Win32.LastError;
            return TransferResult.Failed(
                error == (int)WIN32_ERROR.ERROR_ACCESS_DENIED ? UpdateError.NoWriteAccess : UpdateError.WriteFailed,
                Win32.Describe("Create " + path, error));
        }

        bool keep = false;
        string? digest, writeError = null;
        long written = 0;
        try
        {
            TransferResult result;
            using (var hash = new Sha256())
            {
                result = transport.Get(asset.Url, asset.Size, DownloadLimit, data =>
                {
                    uint n = 0;
                    fixed (byte* p = data)
                        if (!WriteFile(file, p, (uint)data.Length, &n, null) || n != data.Length)
                        {
                            writeError = Win32.Describe("Write " + path, Win32.LastError);
                            return false;
                        }
                    hash.Append(data);
                    written += data.Length;
                    return true;
                }, cancel, progress);
                // on disk before the swap renames it into place, so a power cut cannot leave an empty exe
                if (result.Succeeded && !FlushFileBuffers(file))
                    writeError = Win32.Describe("Flush " + path, Win32.LastError);
                digest = hash.Finish();
            }
            result = Verify(result, writeError, written, digest, asset, cancel is { IsSet: true });
            keep = result.Succeeded;
            return result;
        }
        finally
        {
            CloseHandle(file);
            // also when the progress callback threw
            if (!keep)
                DeleteFile(path);
        }
    }

    // Whether the download may be installed, in the order of UPDATE-PROTOCOL.md, "Installing": the transfer, the
    // size, the SHA-256, and a cancel that came after the last byte.
    internal static TransferResult Verify(TransferResult transfer, string? writeError, long written, string? digest,
        UpdateAsset asset, bool cancelled)
    {
        if (writeError is not null)
            return TransferResult.Failed(UpdateError.WriteFailed, writeError);
        // the transport's cap was the declared size
        if (transfer.Error == UpdateError.TooLarge)
            return TransferResult.Failed(UpdateError.SizeMismatch, "more than the manifest's " + asset.Size + " bytes");
        if (!transfer.Succeeded)
            return transfer;
        if (written != asset.Size)
            return TransferResult.Failed(UpdateError.SizeMismatch, written + " bytes, the manifest says " + asset.Size);
        if (digest != asset.Sha256)
            return TransferResult.Failed(UpdateError.HashMismatch,
                "SHA-256 " + (digest ?? "not computed") + ", the manifest says " + asset.Sha256);
        return cancelled ? TransferResult.Failed(UpdateError.Cancelled) : TransferResult.Done;
    }
}
