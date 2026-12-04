using Windows.Win32.Foundation;
using Windows.Win32.System.Registry;
using static Windows.Win32.PInvoke;

namespace LangBlink.Platform;

// DWORD values of one key under HKEY_CURRENT_USER. Each call opens and closes the key, so no handle stays open.
internal sealed unsafe class Registry(string key)
{
    // HKCU\Software\LangBlink, or HKCU\Software\LangBlink.<profile> under a profile.
    public static Registry ForApp(string appName) => new(@"Software\" + appName);

    public string Key => key;

    // False when the value is missing or not a DWORD; value is then 0.
    public bool TryRead(string name, out uint value)
    {
        uint data = 0, size = sizeof(uint);
        WIN32_ERROR result;
        fixed (char* k = key, n = name)
            result = RegGetValue(HKEY.HKEY_CURRENT_USER, k, n, REG_ROUTINE_FLAGS.RRF_RT_REG_DWORD, null, &data, &size);
        value = result == WIN32_ERROR.NO_ERROR ? data : 0;
        return result == WIN32_ERROR.NO_ERROR;
    }

    // Creates the key when it is missing.
    public bool Write(string name, uint value) =>
        RegSetKeyValue(HKEY.HKEY_CURRENT_USER, key, name, (uint)REG_VALUE_TYPE.REG_DWORD,
            new ReadOnlySpan<byte>(&value, sizeof(uint))) == WIN32_ERROR.NO_ERROR;

    // True when the value is gone afterwards, also when it never existed.
    public bool Delete(string name) =>
        RegDeleteKeyValue(HKEY.HKEY_CURRENT_USER, key, name) is WIN32_ERROR.NO_ERROR or WIN32_ERROR.ERROR_FILE_NOT_FOUND;
}
