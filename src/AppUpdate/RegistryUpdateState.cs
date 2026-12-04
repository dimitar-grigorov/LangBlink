using System.Runtime.InteropServices;
using Windows.Win32.Foundation;
using Windows.Win32.System.Registry;
using static Windows.Win32.PInvoke;

namespace AppUpdate;

// IUpdateState in a key under HKEY_CURRENT_USER, such as an app's State subkey. Each access opens and closes the key,
// so no handle stays open; a value that is missing or not in its form reads as null.
public sealed unsafe class RegistryUpdateState(string key) : IUpdateState
{
    const string LastCheckName = "LastUpdateCheck", NotifiedName = "NotifiedVersion", LastVersionName = "LastVersion";
    // the longest AppVersion, 2147483647.2147483647.2147483647
    const int MaxVersionChars = 32;
    // 9999-12-31T23:59:59Z, the last second DateTimeOffset holds
    const ulong MaxUnixSeconds = 253_402_300_799;

    // Unix seconds in a QWORD.
    public DateTimeOffset? LastCheck
    {
        get
        {
            ulong seconds = 0;
            uint size = sizeof(ulong);
            WIN32_ERROR result;
            fixed (char* k = key, n = LastCheckName)
                result = RegGetValue(HKEY.HKEY_CURRENT_USER, k, n, REG_ROUTINE_FLAGS.RRF_RT_REG_QWORD, null, &seconds, &size);
            return result == WIN32_ERROR.NO_ERROR && seconds <= MaxUnixSeconds
                ? DateTimeOffset.FromUnixTimeSeconds((long)seconds)
                : null;
        }
        set
        {
            if (value is not { } time)
            {
                Delete(LastCheckName);
                return;
            }
            // no stamp a check writes is before 1970
            ulong seconds = (ulong)Math.Max(0, time.ToUnixTimeSeconds());
            RegSetKeyValue(HKEY.HKEY_CURRENT_USER, key, LastCheckName, (uint)REG_VALUE_TYPE.REG_QWORD,
                new ReadOnlySpan<byte>(&seconds, sizeof(ulong)));
        }
    }

    public AppVersion? NotifiedVersion
    {
        get => ReadVersion(NotifiedName);
        set => WriteVersion(NotifiedName, value);
    }

    public AppVersion? LastVersion
    {
        get => ReadVersion(LastVersionName);
        set => WriteVersion(LastVersionName, value);
    }

    // A REG_SZ; a text too long for the buffer is no version either.
    AppVersion? ReadVersion(string name)
    {
        char* text = stackalloc char[MaxVersionChars + 1];
        uint size = (MaxVersionChars + 1) * sizeof(char);
        WIN32_ERROR result;
        fixed (char* k = key, n = name)
            result = RegGetValue(HKEY.HKEY_CURRENT_USER, k, n, REG_ROUTINE_FLAGS.RRF_RT_REG_SZ, null, text, &size);
        if (result != WIN32_ERROR.NO_ERROR)
            return null;
        var value = new ReadOnlySpan<char>(text, (int)(size / sizeof(char))).TrimEnd('\0');
        return AppVersion.TryParse(value, out AppVersion version) ? version : null;
    }

    void WriteVersion(string name, AppVersion? version)
    {
        if (version is not { } v)
        {
            Delete(name);
            return;
        }
        string text = v.ToString() + "\0";
        RegSetKeyValue(HKEY.HKEY_CURRENT_USER, key, name, (uint)REG_VALUE_TYPE.REG_SZ, MemoryMarshal.AsBytes(text.AsSpan()));
    }

    void Delete(string name) => RegDeleteKeyValue(HKEY.HKEY_CURRENT_USER, key, name);
}
