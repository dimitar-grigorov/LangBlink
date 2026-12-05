using System.Globalization;
using Windows.Win32.Foundation;
using Windows.Win32.System.Registry;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using static Windows.Win32.PInvoke;

namespace LangBlink.Layouts;

// The code, country and names of a layout, read from Windows the first time it is seen and kept: the name of a variant
// layout takes a walk over every key under Keyboard Layouts, about 200, which the predecessor did on each switch.
internal static unsafe class LayoutNames
{
    const string LayoutsKey = @"SYSTEM\CurrentControlSet\Control\Keyboard Layouts";

    // A user has a few layouts: a list searched in order takes less code than a dictionary.
    static readonly List<InputLayout> known = [];

    public static InputLayout For(nint hkl)
    {
        foreach (InputLayout layout in known)
            if (layout.Hkl == hkl)
                return layout;
        InputLayout read = Read(hkl);
        known.Add(read);
        return read;
    }

    // The layouts in Windows' list, in its order.
    public static InputLayout[] Installed()
    {
        int count = GetKeyboardLayoutList(0, null);
        var handles = new HKL[Math.Max(count, 0)];
        fixed (HKL* list = handles)
            count = GetKeyboardLayoutList(handles.Length, list);
        var layouts = new InputLayout[Math.Max(count, 0)];
        for (int i = 0; i < layouts.Length; i++)
            layouts[i] = For((nint)handles[i].Value);
        return layouts;
    }

    // Without the cache.
    public static InputLayout Read(nint hkl)
    {
        var language = (ushort)hkl;
        string locale = LocaleName(language);
        return new InputLayout(hkl, Code(LocaleInfo(locale, LOCALE_SISO639LANGNAME), language),
            LocaleInfo(locale, LOCALE_SISO3166CTRYNAME), Tag(locale, language),
            LocaleInfo(locale, LOCALE_SLOCALIZEDDISPLAYNAME), LayoutName((uint)hkl));
    }

    // A language that has settings of its own but no layout in Windows any more: no layout name, and the handle is the
    // language id alone.
    public static InputLayout ForTag(string tag)
    {
        bool named = !tag.StartsWith("lcid-", StringComparison.Ordinal);
        string locale = named ? tag : "";
        ushort language = named ? (ushort)LocaleNameToLCID(tag, 0)
            : ushort.TryParse(tag.AsSpan(5), NumberStyles.AllowHexSpecifier, null, out ushort id) ? id : (ushort)0;
        return new InputLayout(language, Code(LocaleInfo(locale, LOCALE_SISO639LANGNAME), language),
            LocaleInfo(locale, LOCALE_SISO3166CTRYNAME), tag, LocaleInfo(locale, LOCALE_SLOCALIZEDDISPLAYNAME), "");
    }

    public static string Tag(string locale, ushort language) =>
        locale.Length > 0 ? locale : "lcid-" + language.ToString("X4");

    // ISO 639 in capitals, at most three letters; the language id in hex when Windows has no code for it.
    public static string Code(string iso639, ushort language) =>
        iso639.Length == 0 ? language.ToString("X4") : iso639[..Math.Min(iso639.Length, 3)].ToUpperInvariant();

    // The layout's key under Keyboard Layouts: named by the high word, by the whole handle for an IME (0xE...), by the
    // low word when the high one is 0. Null for a variant (0xFnnn), whose key has "Layout Id" nnn.
    public static string? KeyName(uint hkl)
    {
        uint high = hkl >> 16;
        if ((high & 0xF000) == 0xF000)
            return null;
        return ((high & 0xF000) == 0xE000 ? hkl : high != 0 ? high : hkl & 0xFFFF).ToString("X8");
    }

    static string LocaleName(ushort language)
    {
        Span<char> name = stackalloc char[(int)LOCALE_NAME_MAX_LENGTH];
        int length = LCIDToLocaleName(language, name, 0);
        return length > 1 ? new string(name[..(length - 1)]) : "";
    }

    // Empty when the locale or the value is unknown.
    static string LocaleInfo(string locale, uint type)
    {
        if (locale.Length == 0)
            return "";
        Span<char> value = stackalloc char[128];
        int length = GetLocaleInfoEx(locale, type, value);
        return length > 1 ? new string(value[..(length - 1)]) : "";
    }

    // In the language of the Windows interface where the entry has a display name, else its English text.
    static string LayoutName(uint hkl)
    {
        HKEY key = LayoutKey(hkl);
        if (key.IsNull)
            return "";
        string name = Text(key, "Layout Display Name", mui: true);
        if (name.Length == 0)
            name = Text(key, "Layout Text", mui: false);
        RegCloseKey(key);
        return name;
    }

    static HKEY LayoutKey(uint hkl)
    {
        string? name = KeyName(hkl);
        if (name is not null)
            return Open(HKEY.HKEY_LOCAL_MACHINE, LayoutsKey + @"\" + name);

        HKEY layouts = Open(HKEY.HKEY_LOCAL_MACHINE, LayoutsKey);
        if (layouts.IsNull)
            return default;
        uint wanted = (hkl >> 16) & 0x0FFF;
        HKEY found = default;
        char* sub = stackalloc char[256];
        for (uint i = 0; found.IsNull; i++)
        {
            uint length = 256;
            WIN32_ERROR result = RegEnumKeyEx(layouts, i, sub, &length, null, default, null, null);
            // a name longer than a layout's
            if (result == WIN32_ERROR.ERROR_MORE_DATA)
                continue;
            if (result != WIN32_ERROR.NO_ERROR)
                break;
            HKEY key = Open(layouts, new string(sub, 0, (int)length));
            if (key.IsNull)
                continue;
            if (uint.TryParse(Text(key, "Layout Id", mui: false), NumberStyles.AllowHexSpecifier, null, out uint id)
                && id == wanted)
                found = key;
            else
                RegCloseKey(key);
        }
        RegCloseKey(layouts);
        return found;
    }

    static HKEY Open(HKEY parent, string path) =>
        RegOpenKeyEx(parent, path, 0, REG_SAM_FLAGS.KEY_READ, out HKEY key) == WIN32_ERROR.NO_ERROR ? key : default;

    // Empty when missing or longer than a layout's name. A display name points into a system DLL: RegLoadMUIString.
    static string Text(HKEY key, string value, bool mui)
    {
        const int Chars = 128;
        char* text = stackalloc char[Chars];
        uint size = Chars * sizeof(char);
        WIN32_ERROR result;
        fixed (char* name = value)
            result = mui
                ? RegLoadMUIString(key, name, text, size, null, 0, default)
                : RegGetValue(key, default, name, REG_ROUTINE_FLAGS.RRF_RT_REG_SZ, null, text, &size);
        return result == WIN32_ERROR.NO_ERROR ? new string(text) : "";
    }
}
