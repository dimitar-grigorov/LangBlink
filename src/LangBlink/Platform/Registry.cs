using System.Runtime.InteropServices;
using Windows.Win32.Foundation;
using Windows.Win32.System.Registry;
using static Windows.Win32.PInvoke;

namespace LangBlink.Platform;

// Values of one key under HKEY_CURRENT_USER, DWORD unless a method says otherwise. Each call opens and closes the key,
// so no handle stays open. machine: under HKEY_LOCAL_MACHINE, for TryRead and TryReadString only.
internal sealed unsafe class Registry(string key, bool machine = false)
{
    public string Key => key;

    HKEY Root => machine ? HKEY.HKEY_LOCAL_MACHINE : HKEY.HKEY_CURRENT_USER;

    // False when the value is missing or not a DWORD; value is then 0.
    public bool TryRead(string name, out uint value)
    {
        uint data = 0, size = sizeof(uint);
        WIN32_ERROR result;
        fixed (char* k = key, n = name)
            result = RegGetValue(Root, k, n, REG_ROUTINE_FLAGS.RRF_RT_REG_DWORD, null, &data, &size);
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
    // A REG_SZ value; false when it is missing or of another type, also REG_EXPAND_SZ, which the app never writes.
    public bool TryReadString(string name, out string value)
    {
        value = "";
        fixed (char* k = key, n = name)
        {
            uint size = 0;
            const REG_ROUTINE_FLAGS Text = REG_ROUTINE_FLAGS.RRF_RT_REG_SZ;
            if (RegGetValue(Root, k, n, Text, null, null, &size) != WIN32_ERROR.NO_ERROR)
                return false;
            var text = new char[size / sizeof(char) + 1];
            size = (uint)(text.Length * sizeof(char));
            fixed (char* t = text)
                if (RegGetValue(Root, k, n, Text, null, t, &size) != WIN32_ERROR.NO_ERROR)
                    return false;
            value = new string(text, 0, (int)(size / sizeof(char))).TrimEnd((char)0);
            return true;
        }
    }

    public bool WriteString(string name, string value) =>
        RegSetKeyValue(HKEY.HKEY_CURRENT_USER, key, name, (uint)REG_VALUE_TYPE.REG_SZ,
            MemoryMarshal.AsBytes((value + (char)0).AsSpan())) == WIN32_ERROR.NO_ERROR;

    // The bytes of a REG_BINARY value that fits into data; false when it is missing, longer or of another type.
    public bool TryReadBinary(string name, Span<byte> data, out int size)
    {
        uint read = (uint)data.Length;
        WIN32_ERROR result;
        fixed (char* k = key, n = name)
        fixed (byte* d = data)
            result = RegGetValue(HKEY.HKEY_CURRENT_USER, k, n, REG_ROUTINE_FLAGS.RRF_RT_REG_BINARY, null, d, &read);
        size = result == WIN32_ERROR.NO_ERROR ? (int)read : 0;
        return result == WIN32_ERROR.NO_ERROR;
    }

    // The names of the key's values, of any type; none when the key is missing. A name past the buffer is skipped:
    // no value of the app is that long.
    public string[] ValueNames()
    {
        var names = new List<string>();
        if (RegOpenKeyEx(HKEY.HKEY_CURRENT_USER, key, 0, REG_SAM_FLAGS.KEY_READ, out HKEY open) != WIN32_ERROR.NO_ERROR)
            return [];
        const int Chars = 256;
        char* name = stackalloc char[Chars];
        for (uint i = 0; ; i++)
        {
            uint length = Chars;
            WIN32_ERROR result = RegEnumValue(open, i, name, &length, null, null, null, null);
            if (result == WIN32_ERROR.NO_ERROR)
                names.Add(new string(name, 0, (int)length));
            else if (result != WIN32_ERROR.ERROR_MORE_DATA)
                break;
        }
        RegCloseKey(open);
        return [.. names];
    }

    // The names of the key's subkeys; none when the key is missing. A name past the buffer is skipped, as above.
    public string[] SubkeyNames()
    {
        var names = new List<string>();
        if (RegOpenKeyEx(HKEY.HKEY_CURRENT_USER, key, 0, REG_SAM_FLAGS.KEY_READ, out HKEY open) != WIN32_ERROR.NO_ERROR)
            return [];
        const int Chars = 256;
        char* name = stackalloc char[Chars];
        for (uint i = 0; ; i++)
        {
            uint length = Chars;
            WIN32_ERROR result = RegEnumKeyEx(open, i, name, &length, null, default, null, null);
            if (result == WIN32_ERROR.NO_ERROR)
                names.Add(new string(name, 0, (int)length));
            else if (result != WIN32_ERROR.ERROR_MORE_DATA)
                break;
        }
        RegCloseKey(open);
        return [.. names];
    }

    // The key with its values and subkeys; true when it is gone afterwards, also when it never existed.
    public bool DeleteTree() =>
        RegDeleteTree(HKEY.HKEY_CURRENT_USER, key) is WIN32_ERROR.NO_ERROR or WIN32_ERROR.ERROR_FILE_NOT_FOUND;
}
