using Windows.Win32.Security.Cryptography;
using static Windows.Win32.PInvoke;

namespace AppUpdate;

// SHA-256 of a download, computed as its parts arrive. BCrypt directly: System.Security.Cryptography's IncrementalHash
// cost 65 KB more in a NativeAOT probe (2026-12-04).
sealed class Sha256 : IDisposable
{
    // BCrypt's ready-made SHA-256 handle (Windows 10 and later): no algorithm provider to open and close.
    readonly BCRYPT_HASH_HANDLE hash;
    bool failed;

    public Sha256() =>
        failed = BCryptCreateHash(BCRYPT_ALG_HANDLE.BCRYPT_SHA256_ALG_HANDLE, out hash, default, default, 0).Value < 0;

    public void Append(ReadOnlySpan<byte> data)
    {
        if (!failed)
            failed = BCryptHashData(hash, data, 0).Value < 0;
    }

    // Lower-case hex like the manifest's; null when BCrypt failed.
    public string? Finish()
    {
        Span<byte> digest = stackalloc byte[32];
        return failed || BCryptFinishHash(hash, digest, 0).Value < 0 ? null : Convert.ToHexStringLower(digest);
    }

    public unsafe void Dispose()
    {
        if (hash.Value != null)
            BCryptDestroyHash(hash);
    }
}
