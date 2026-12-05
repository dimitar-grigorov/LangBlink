using System.Globalization;
using System.Text;
using Windows.Win32.Foundation;
using Windows.Win32.System.Registry;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using static Windows.Win32.PInvoke;

namespace LangBlink.Layouts;

// The code, country and names of a layout, read from Windows the first time it is seen and kept: the name of a variant
// layout takes a walk over every key under Keyboard Layouts, about 200, too slow for every switch.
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

    // Windows' list in its order, what it switches through, even a substituted layout beside its substitute.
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
        string name = LayoutName((uint)hkl, out string klid);
        return new InputLayout(hkl, Code(LocaleInfo(locale, LOCALE_SISO639LANGNAME), language),
            LocaleInfo(locale, LOCALE_SISO3166CTRYNAME), Tag(locale, language),
            LocaleInfo(locale, LOCALE_SLOCALIZEDDISPLAYNAME), name, klid);
    }

    // The handle Windows would give the layout, for --simulate: a variant's high word carries its Layout Id.
    public static nint Hkl(ushort language, uint klid)
    {
        if ((klid & 0xF0000000) == 0xE0000000)
            return (int)klid;
        uint high = klid & 0xFFFF;
        HKEY key = Open(HKEY.HKEY_LOCAL_MACHINE, LayoutsKey + @"\" + klid.ToString("X8"));
        if (!key.IsNull)
        {
            if (uint.TryParse(Text(key, "Layout Id", mui: false), NumberStyles.AllowHexSpecifier, null, out uint id))
                high = 0xF000 | id;
            RegCloseKey(key);
        }
        // sign-extended, as Windows hands a handle out on x64
        return (int)(high << 16 | language);
    }

    // What a name adds to the language: three letters, the words' initials where two collide, then a digit.
    public static string[] Abbreviations(string language, IReadOnlyList<string> names)
    {
        int cut = language.IndexOf(" (", StringComparison.Ordinal);
        string bare = cut > 0 ? language[..cut] : language;
        var words = new List<string>[names.Count];
        var result = new string[names.Count];
        for (int i = 0; i < names.Count; i++)
        {
            words[i] = Words(Variant(names[i], bare));
            result[i] = Letters(words[i], Math.Min(words[i].Count, 1));
        }
        bool[] clash = Clashes(result);
        for (int i = 0; i < result.Length; i++)
            if (clash[i])
                result[i] = Letters(words[i], Math.Min(words[i].Count, 3));
        clash = Clashes(result);
        for (int i = 0, n = 0; i < result.Length; i++)
            if (clash[i])
                result[i] = result[i][..Math.Min(result[i].Length, 2)] + (++n % 10);
        return result;
    }

    // The part of a layout's name past the language, else in its last parentheses, else all of it.
    static string Variant(string name, string language)
    {
        if (language.Length > 0 && name.StartsWith(language, StringComparison.OrdinalIgnoreCase)
            && (name.Length == language.Length || !char.IsLetterOrDigit(name[language.Length])))
            return name[language.Length..];
        int open = name.LastIndexOf('(');
        return open >= 0 && name.EndsWith(')') ? name[(open + 1)..^1] : name;
    }

    static List<string> Words(string text)
    {
        var words = new List<string>();
        int start = -1;
        for (int i = 0; i <= text.Length; i++)
        {
            bool letter = i < text.Length && char.IsLetterOrDigit(text[i]);
            if (letter && start < 0)
                start = i;
            else if (!letter && start >= 0)
            {
                words.Add(text[start..i]);
                start = -1;
            }
        }
        return words;
    }

    // The initials of the first words, then the letters of the last of them, up to three, in lower case.
    static string Letters(List<string> words, int initials)
    {
        var text = new StringBuilder();
        for (int i = 0; i < initials - 1; i++)
            text.Append(words[i][0]);
        for (int i = Math.Max(initials - 1, 0); initials > 0 && i < words.Count; i++)
            foreach (char c in words[i])
                if (text.Length < 3)
                    text.Append(c);
        return text.ToString().ToLowerInvariant();
    }

    static bool[] Clashes(string[] texts)
    {
        var clash = new bool[texts.Length];
        for (int i = 0; i < texts.Length; i++)
            for (int j = i + 1; j < texts.Length; j++)
                if (texts[i] == texts[j])
                    clash[i] = clash[j] = true;
        return clash;
    }

    // A language with settings but no layout in Windows any more; the handle is the language id alone.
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

    // By the high word, the whole handle for an IME, the low word when the high is 0; null for a variant (0xFnnn).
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

    // In the Windows interface's language where it can; klid falls back to the handle, unique on this PC at least.
    static string LayoutName(uint hkl, out string klid)
    {
        HKEY key = LayoutKey(hkl, out string? found);
        klid = found ?? hkl.ToString("X8");
        if (key.IsNull)
            return "";
        string name = Text(key, "Layout Display Name", mui: true);
        if (name.Length == 0)
            name = Text(key, "Layout Text", mui: false);
        RegCloseKey(key);
        return name;
    }

    static HKEY LayoutKey(uint hkl, out string? name)
    {
        name = KeyName(hkl);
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
            string subName = new(sub, 0, (int)length);
            HKEY key = Open(layouts, subName);
            if (key.IsNull)
                continue;
            if (uint.TryParse(Text(key, "Layout Id", mui: false), NumberStyles.AllowHexSpecifier, null, out uint id)
                && id == wanted)
            {
                found = key;
                name = subName;
            }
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
