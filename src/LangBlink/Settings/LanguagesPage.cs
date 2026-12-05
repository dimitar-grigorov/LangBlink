using System.Drawing;
using LangBlink.Indicator;
using LangBlink.Layouts;
using LangBlink.Platform;
using Windows.Win32.Foundation;
using Windows.Win32.Globalization;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.System.SystemServices;
using Windows.Win32.UI.Controls;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;
using static Windows.Win32.PInvoke;

namespace LangBlink.Settings;

// A row of the Languages tab: a language installed in Windows, or one with settings of its own that is not any more.
internal sealed class LanguageEntry(InputLayout layout, string layouts, bool installed)
{
    // The language's first layout, or for one not installed a layout made from the tag.
    public InputLayout Layout => layout;
    public string Tag => layout.Tag;
    // "Bulgarian (Phonetic), Bulgarian"; empty for one not installed.
    public string Layouts => layouts;
    public bool Installed => installed;
    public string Name => layout.LanguageName.Length > 0 ? layout.LanguageName : layout.Tag;
}

// Where the page's parts go, at 96 DPI: the list takes the height the other parts leave.
internal sealed class LanguagesLayout(int listHeight, int titleY, int[] rowY, int noteY, int keepY)
{
    public int ListHeight => listHeight;
    public int TitleY => titleY;
    // Per row of Schema.LanguageRows; -1 for a row without a control of its own.
    public int[] RowY => rowY;
    // The note "Same color as" with "Reset this language"; "Reset all languages" goes under that button.
    public int NoteY => noteY;
    public int KeepY => keepY;
}

// The Languages tab: the list of languages, and under it the selected one's own look, its controls made from
// Schema.LanguageRows as SettingsForm makes the other tabs' from Schema.Rows. Nothing is edited in the list itself.
internal sealed unsafe class LanguagesPage
{
    public static readonly int Tab = Array.IndexOf(Schema.Tabs, Strings.TabLanguages);

    // A row's input is IdRowFirst plus its place in Schema.LanguageRows, a color's "Automatic" IdAutoFirst plus it.
    public const int IdList = 500, IdReset = 501, IdKeepPreview = 502, IdResetAll = 503, IdRowFirst = 510,
        IdAutoFirst = 520;

    // At 96 DPI; the language column takes the rest of the list's width.
    const int ShowsWidth = 50, FlagWidth = 50, BubbleWidth = 64, ResetWidth = 140;

    // Installed languages in Windows' order, their layouts grouped by tag, then the stored ones not installed by tag.
    public static LanguageEntry[] Merge(IReadOnlyList<InputLayout> installed, LanguageSettings[] stored,
        Func<string, InputLayout> forTag)
    {
        var entries = new List<LanguageEntry>();
        for (int i = 0; i < installed.Count; i++)
        {
            if (Find(entries, installed[i].Tag) >= 0)
                continue;
            string layouts = "";
            for (int j = i; j < installed.Count; j++)
                if (string.Equals(installed[j].Tag, installed[i].Tag, StringComparison.OrdinalIgnoreCase)
                    && installed[j].LayoutName.Length > 0)
                    layouts += (layouts.Length > 0 ? ", " : "") + installed[j].LayoutName;
            entries.Add(new LanguageEntry(installed[i], layouts, installed: true));
        }
        int first = entries.Count;
        foreach (LanguageSettings language in stored)
        {
            if (Find(entries, language.Tag) >= 0)
                continue;
            int at = entries.Count;
            while (at > first && string.Compare(entries[at - 1].Tag, language.Tag, StringComparison.OrdinalIgnoreCase) > 0)
                at--;
            entries.Insert(at, new LanguageEntry(forTag(language.Tag), "", installed: false));
        }
        return [.. entries];
    }

    // The row of tag after the list was made again, so the selection stays on its language; the first when it is gone.
    public static int Reselect(LanguageEntry[] entries, string? tag)
    {
        for (int i = 0; i < entries.Length; i++)
            if (string.Equals(entries[i].Tag, tag, StringComparison.OrdinalIgnoreCase))
                return i;
        return 0;
    }

    // Windows' layouts as last read, in its order; a layout added or removed, or the order changed, makes them differ.
    public static bool SameLayouts(InputLayout[] a, InputLayout[] b)
    {
        if (a.Length != b.Length)
            return false;
        for (int i = 0; i < a.Length; i++)
            if (a[i].Hkl != b[i].Hkl)
                return false;
        return true;
    }

    static int Find(List<LanguageEntry> entries, string tag)
    {
        for (int i = 0; i < entries.Count; i++)
            if (string.Equals(entries[i].Tag, tag, StringComparison.OrdinalIgnoreCase))
                return i;
        return -1;
    }

    // The list's columns: the language, what the bubble shows in place of the code, the flag's country, and whether the
    // bubble shows.
    public static string[] Texts(LanguageEntry entry, Settings settings)
    {
        string country = settings.Country(entry.Layout);
        return
        [
            entry.Installed ? entry.Name : Strings.NotInstalled(entry.Name),
            settings.Code(entry.Layout),
            Flags.Find(country) >= 0 ? country : Strings.FlagNoneShort,
            settings.Language(entry.Tag) is { Hide: not 0 } ? Strings.BubbleHidden : Strings.BubbleShown,
        ];
    }

    // The other installed languages of the same color as the selected one; empty when none, or for one not installed.
    public static string SameColor(LanguageEntry[] entries, uint[] colors, int selected)
    {
        if (selected < 0 || selected >= entries.Length || !entries[selected].Installed)
            return "";
        string names = "";
        for (int i = 0; i < entries.Length; i++)
            if (i != selected && entries[i].Installed && colors[i] == colors[selected])
                names += (names.Length > 0 ? ", " : "") + entries[i].Name;
        return names.Length > 0 ? Strings.SameColor(names) : "";
    }

    // The flag list: 0 automatic, 1 none, then the countries in the list's order.
    public static int FlagIndex(LanguageSettings language, string[] countries) => language.Flag switch
    {
        FlagChoice.None => 1,
        FlagChoice.Other when Array.IndexOf(countries, language.FlagCountry) is int at and >= 0 => 2 + at,
        _ => 0,
    };

    public static void SetFlag(LanguageSettings language, int index, string[] countries)
    {
        language.Flag = index switch { 0 => FlagChoice.Auto, 1 => FlagChoice.None, _ => FlagChoice.Other };
        language.FlagCountry = index >= 2 && index - 2 < countries.Length ? countries[index - 2] : "";
    }

    // From the top: the list, a group's gap, the selected language's name as a title, the rows, the note's line, and
    // after another gap "Keep the preview shown"; the list is as high as the rest leaves of pageHeight.
    public static LanguagesLayout Plan(int pageHeight, bool compact)
    {
        SettingsForm.Spacing space = SettingsForm.SpacingFor(compact);
        LanguageRow[] rows = Schema.LanguageRows;
        var rowY = new int[rows.Length];
        int y = space.TitleHeight;
        bool first = true, lastCheck = false;
        for (int i = 0; i < rows.Length; i++)
        {
            rowY[i] = -1;
            if (rows[i].Label.Length == 0)
                continue;
            bool check = rows[i].Kind == SettingKind.Switch;
            if (!first)
                y += check && lastCheck ? SettingsForm.SwitchGap : space.RowGap;
            rowY[i] = y;
            y += SettingsForm.RowHeight;
            (first, lastCheck) = (false, check);
        }
        int noteY = y + space.RowGap, keepY = noteY + SettingsForm.RowHeight + space.GroupGap;
        int detail = keepY + SettingsForm.RowHeight, titleY = pageHeight - detail;
        for (int i = 0; i < rowY.Length; i++)
            if (rowY[i] >= 0)
                rowY[i] += titleY;
        return new LanguagesLayout(titleY - space.GroupGap, titleY, rowY, titleY + noteY, titleY + keepY);
    }

    readonly HWND parent;
    readonly HWND list, title, note, reset, resetAll, keep;
    // Per row of Schema.LanguageRows: its label, input, a color's "Automatic" and a text's hint; null where none.
    readonly HWND[] labels, inputs, autos, hints;
    InputLayout[] installed;
    // The flag pack's countries and their names in the flag list's order, made once for the process and listed only
    // when the tab first shows: made at each open they kept growing the process.
    static string[]? countries, countryNames;
    bool countriesListed;
    // The selected language's, for the flag list once it has its countries.
    LanguageSettings? shownLanguage;
    LanguageEntry[] entries = [];
    uint[] colors = [];
    string[][] texts = [];
    LanguagesLayout plan;
    HIMAGELIST images;
    Swatch swatch;
    int imageSide, selected;
    string autoFlag = "";
    uint dpi = Dpi.Standard;
    bool loading;

    // others: texts of the whole window, whose mnemonics the labels leave alone. The controls start hidden.
    public LanguagesPage(HWND parent, string others)
    {
        this.parent = parent;
        installed = LayoutNames.Installed();
        LanguageRow[] rows = Schema.LanguageRows;
        labels = new HWND[rows.Length];
        inputs = new HWND[rows.Length];
        autos = new HWND[rows.Length];
        hints = new HWND[rows.Length];
        var texts = new List<string>();
        foreach (LanguageRow row in rows)
            if (row.Label.Length > 0)
                texts.Add(row.Label);
        texts.Add(Strings.KeepPreview);
        string[] marked = SettingsForm.Mnemonics(texts, others + Strings.ButtonResetLanguage
            + Strings.ButtonResetAllLanguages);

        list = Child(WC_LISTVIEW, "", WINDOW_STYLE.WS_TABSTOP | (WINDOW_STYLE)(LVS_REPORT | LVS_SINGLESEL
            | LVS_SHOWSELALWAYS | LVS_NOSORTHEADER), IdList, WINDOW_EX_STYLE.WS_EX_CLIENTEDGE);
        SetWindowTheme(list, "Explorer", null);
        uint extended = LVS_EX_FULLROWSELECT | LVS_EX_DOUBLEBUFFER;
        SendMessage(list, LVM_SETEXTENDEDLISTVIEWSTYLE, extended, (nint)extended);
        string[] columns = [Strings.ColumnLanguage, Strings.ColumnShows, Strings.ColumnFlag, Strings.ColumnBubble];
        for (int i = 0; i < columns.Length; i++)
            fixed (char* text = columns[i])
            {
                var column = new LVCOLUMNW { mask = LVCOLUMNW_MASK.LVCF_TEXT, pszText = text };
                SendMessage(list, LVM_INSERTCOLUMNW, (nuint)i, (nint)(&column));
            }
        title = Child("STATIC", "", (WINDOW_STYLE)STATIC_STYLES.SS_ENDELLIPSIS);
        int next = 0;
        for (int i = 0; i < rows.Length; i++)
        {
            LanguageRow row = rows[i];
            if (row.Label.Length == 0)
                continue;
            string label = marked[next++];
            int id = IdRowFirst + i;
            switch (row.Kind)
            {
                case SettingKind.Switch:
                    inputs[i] = Child("BUTTON", label, WINDOW_STYLE.WS_TABSTOP | (WINDOW_STYLE)BS_AUTOCHECKBOX, id);
                    break;
                case SettingKind.Color:
                    labels[i] = Child("STATIC", label, 0);
                    inputs[i] = Child("BUTTON", Strings.ButtonChangeColor, WINDOW_STYLE.WS_TABSTOP, id);
                    autos[i] = Child("BUTTON", Strings.ColorAutomatic, WINDOW_STYLE.WS_TABSTOP
                        | (WINDOW_STYLE)BS_AUTOCHECKBOX, IdAutoFirst + i);
                    break;
                case SettingKind.Text:
                    labels[i] = Child("STATIC", label, 0);
                    inputs[i] = Child("EDIT", "", WINDOW_STYLE.WS_TABSTOP | (WINDOW_STYLE)ES_AUTOHSCROLL, id,
                        WINDOW_EX_STYLE.WS_EX_CLIENTEDGE);
                    SendMessage(inputs[i], EM_SETLIMITTEXT, (nuint)row.Max, 0);
                    hints[i] = Child("STATIC", "", 0);
                    break;
                default:
                    // the flag's list, which carries its country too
                    labels[i] = Child("STATIC", label, 0);
                    inputs[i] = Child("COMBOBOX", "", WINDOW_STYLE.WS_TABSTOP | WINDOW_STYLE.WS_VSCROLL
                        | (WINDOW_STYLE)CBS_DROPDOWNLIST, id);
                    foreach (string name in (string[])[Strings.FlagAutomaticNone, Strings.FlagNone])
                        fixed (char* text = name)
                            SendMessage(inputs[i], CB_ADDSTRING, 0, (nint)text);
                    break;
            }
        }
        note = Child("STATIC", "", (WINDOW_STYLE)STATIC_STYLES.SS_ENDELLIPSIS);
        reset = Child("BUTTON", Strings.ButtonResetLanguage, WINDOW_STYLE.WS_TABSTOP, IdReset);
        resetAll = Child("BUTTON", Strings.ButtonResetAllLanguages, WINDOW_STYLE.WS_TABSTOP, IdResetAll);
        keep = Child("BUTTON", marked[next], WINDOW_STYLE.WS_TABSTOP | (WINDOW_STYLE)BS_AUTOCHECKBOX, IdKeepPreview);
        plan = Plan(0, compact: false);
    }

    HWND Child(string className, string text, WINDOW_STYLE style, int id = 0, WINDOW_EX_STYLE exStyle = 0) =>
        CreateWindowEx(exStyle, className, text, WINDOW_STYLE.WS_CHILD | style, 0, 0, 0, 0, parent, (HMENU)(nint)id,
            Window.Module, null);

    // The flag pack's countries sorted by their names in the language of Windows.
    static string[] Countries(out string[] names)
    {
        var codes = new string[Flags.Count];
        names = new string[codes.Length];
        for (int i = 0; i < codes.Length; i++)
        {
            codes[i] = Flags.Country(i);
            names[i] = CountryName(codes[i]);
            for (int j = i; j > 0 && CompareNames(names[j - 1], names[j]) > 0; j--)
            {
                (names[j - 1], names[j]) = (names[j], names[j - 1]);
                (codes[j - 1], codes[j]) = (codes[j], codes[j - 1]);
            }
        }
        return codes;
    }

    // As the user's language sorts, which string.Compare cannot under InvariantGlobalization; locale null for the
    // user's.
    public static int CompareNames(string a, string b, string? locale = null)
    {
        int result;
        fixed (char* first = a, second = b, name = locale)
            result = (int)CompareStringEx(name, COMPARE_STRING_FLAGS.LINGUISTIC_IGNORECASE, first, a.Length, second,
                b.Length, null, null, 0);
        return result == 0 ? string.CompareOrdinal(a, b) : result - 2;
    }

    // GetGeoInfoEx came with Windows 10 1709: bound at run time, so the exe still starts on 1607, where the list shows
    // the codes.
    static readonly delegate* unmanaged[Stdcall]<char*, SYSGEOTYPE, char*, int, int> GetGeoInfoEx = GeoInfoEx();

    static delegate* unmanaged[Stdcall]<char*, SYSGEOTYPE, char*, int, int> GeoInfoEx()
    {
        fixed (byte* name = "GetGeoInfoEx"u8)
            return (delegate* unmanaged[Stdcall]<char*, SYSGEOTYPE, char*, int, int>)
                GetProcAddress(GetModuleHandle("kernel32.dll"), new PCSTR(name)).Value;
    }

    // The code itself when Windows has no name for it.
    static string CountryName(string country)
    {
        if (GetGeoInfoEx == null)
            return country;
        char* name = stackalloc char[128];
        int length;
        fixed (char* code = country)
            length = GetGeoInfoEx(code, SYSGEOTYPE.GEO_FRIENDLYNAME, name, 128);
        return length > 1 ? new string(name, 0, length - 1) : country;
    }

    public LanguageEntry? Selected => selected >= 0 && selected < entries.Length ? entries[selected] : null;

    // pageHeight: the other tabs' tallest page, so that this one adds no height; the next Layout places the controls.
    public void Space(int pageHeight, bool compact) => plan = Plan(pageHeight, compact);

    public void Layout(uint dpi, Point origin)
    {
        this.dpi = dpi;
        const int Indent = SettingsForm.Indent, Field = SettingsForm.Indent + SettingsForm.LabelWidth;
        const int RowHeight = SettingsForm.RowHeight, TextDrop = SettingsForm.TextDrop, TextHeight = SettingsForm.TextHeight;
        const int PageWidth = SettingsForm.PageWidth, Gap = SettingsForm.UnitGap, AutoWidth = SettingsForm.ChoiceButtonWidth;
        Place(list, 0, 0, PageWidth, plan.ListHeight);
        int[] widths = [0, ShowsWidth, FlagWidth, BubbleWidth];
        int rest = Dpi.Scale(PageWidth, dpi) - 2 * GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CXEDGE, dpi)
            - GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CXVSCROLL, dpi);
        for (int i = 1; i < widths.Length; i++)
        {
            SendMessage(list, LVM_SETCOLUMNWIDTH, (nuint)i, Dpi.Scale(widths[i], dpi));
            rest -= Dpi.Scale(widths[i], dpi);
        }
        SendMessage(list, LVM_SETCOLUMNWIDTH, 0, rest);
        Place(title, 0, plan.TitleY, PageWidth, TextHeight);
        for (int i = 0; i < inputs.Length; i++)
        {
            int y = plan.RowY[i];
            if (y < 0)
                continue;
            Place(labels[i], Indent, y + TextDrop, SettingsForm.LabelWidth, TextHeight);
            switch (Schema.LanguageRows[i].Kind)
            {
                case SettingKind.Switch:
                    Place(inputs[i], Indent, y, PageWidth - Indent, RowHeight);
                    break;
                case SettingKind.Color:
                    Place(inputs[i], Field, y, SettingsForm.ChoiceWidth - AutoWidth - 2 * Gap, RowHeight);
                    Place(autos[i], PageWidth - AutoWidth - Gap, y, AutoWidth + Gap, RowHeight);
                    break;
                case SettingKind.Text:
                    Place(inputs[i], Field, y, SettingsForm.EditWidth, RowHeight);
                    Place(hints[i], Field + SettingsForm.EditWidth + Gap, y + TextDrop,
                        SettingsForm.ChoiceWidth - SettingsForm.EditWidth - Gap, TextHeight);
                    break;
                default:
                    Place(inputs[i], Field, y, SettingsForm.ChoiceWidth, SettingsForm.ListHeight);
                    break;
            }
        }
        Place(note, Indent, plan.NoteY + TextDrop, PageWidth - Indent - ResetWidth - Gap, TextHeight);
        Place(reset, PageWidth - ResetWidth, plan.NoteY, ResetWidth, RowHeight);
        Place(keep, Indent, plan.KeepY, PageWidth - Indent - ResetWidth - Gap, RowHeight);
        Place(resetAll, PageWidth - ResetWidth, plan.KeepY, ResetWidth, RowHeight);

        void Place(HWND control, int x, int y, int width, int height)
        {
            if (!control.IsNull)
                SetWindowPos(control, default, origin.X + Dpi.Scale(x, dpi), origin.Y + Dpi.Scale(y, dpi),
                    Dpi.Scale(width, dpi), Dpi.Scale(height, dpi),
                    SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
        }
    }

    public void SetTitleFont(HFONT font) => SendMessage(title, WM_SETFONT, (nuint)(nint)font.Value, 1);

    public void Show(bool shown)
    {
        if (shown && !countriesListed)
            ListCountries();
        SHOW_WINDOW_CMD show = shown ? SHOW_WINDOW_CMD.SW_SHOWNA : SHOW_WINDOW_CMD.SW_HIDE;
        foreach (HWND control in (HWND[])[list, title, note, reset, resetAll, keep, .. labels, .. inputs, .. autos,
            .. hints])
            if (!control.IsNull)
                ShowWindow(control, show);
    }

    void ListCountries()
    {
        countries ??= Countries(out countryNames);
        countriesListed = true;
        for (int i = 0; i < inputs.Length; i++)
            if (Schema.LanguageRows[i].Kind == SettingKind.Choice)
            {
                foreach (string name in countryNames!)
                    fixed (char* text = name)
                        SendMessage(inputs[i], CB_ADDSTRING, 0, (nint)text);
                if (shownLanguage is not null)
                    SendMessage(inputs[i], CB_SETCURSEL, (nuint)FlagIndex(shownLanguage, countries), 0);
            }
    }

    // Windows' layouts read again, as when the window comes to the front; true when they changed, and the next Load
    // shows them.
    public bool Refresh()
    {
        InputLayout[] now = LayoutNames.Installed();
        if (SameLayouts(now, installed))
            return false;
        installed = now;
        return true;
    }

    // The list made again only when its languages change, as after "Reset this language" on one not installed.
    public void Load(Settings settings)
    {
        loading = true;
        LanguageEntry[] merged = Merge(installed, settings.Languages, LayoutNames.ForTag);
        if (!SameTags(merged, entries))
        {
            string? tag = Selected?.Tag;
            entries = merged;
            texts = new string[entries.Length][];
            SendMessage(list, LVM_DELETEALLITEMS, 0, 0);
            selected = Reselect(entries, tag);
            for (int i = 0; i < entries.Length; i++)
            {
                fixed (char* empty = "")
                {
                    var item = new LVITEMW { mask = LIST_VIEW_ITEM_FLAGS.LVIF_TEXT | LIST_VIEW_ITEM_FLAGS.LVIF_IMAGE,
                        iItem = i, iImage = i, pszText = empty };
                    SendMessage(list, LVM_INSERTITEMW, 0, (nint)(&item));
                }
            }
            selected = Math.Min(selected, entries.Length - 1);
            var state = new LVITEMW { stateMask = LIST_VIEW_ITEM_STATE_FLAGS.LVIS_SELECTED | LIST_VIEW_ITEM_STATE_FLAGS.LVIS_FOCUSED };
            state.state = state.stateMask;
            SendMessage(list, LVM_SETITEMSTATE, (nuint)selected, (nint)(&state));
            SendMessage(list, LVM_ENSUREVISIBLE, (nuint)selected, 0);
        }
        else
            entries = merged;
        bool light = settings.Theme == ThemeChoice.MatchWindows && WindowsTheme.AppsLight();
        uint[] next = new uint[entries.Length];
        for (int i = 0; i < entries.Length; i++)
            next[i] = settings.LanguageColorOf(entries[i].Tag, light);
        if (images.IsNull || imageSide != ColorPicker.SwatchSide(dpi) || !next.AsSpan().SequenceEqual(colors))
            Images(next);
        colors = next;
        for (int i = 0; i < entries.Length; i++)
        {
            string[] row = Texts(entries[i], settings);
            for (int column = 0; column < row.Length; column++)
                if (texts[i] is null || texts[i][column] != row[column])
                    fixed (char* text = row[column])
                    {
                        var item = new LVITEMW { iSubItem = column, pszText = text };
                        SendMessage(list, LVM_SETITEMTEXTW, (nuint)i, (nint)(&item));
                    }
            texts[i] = row;
        }
        LoadDetail(settings);
        loading = false;
    }

    static bool SameTags(LanguageEntry[] a, LanguageEntry[] b)
    {
        if (a.Length != b.Length)
            return false;
        for (int i = 0; i < a.Length; i++)
            if (a[i].Tag != b[i].Tag)
                return false;
        return true;
    }

    // The swatches at a small icon's size for the DPI; the list frees the last one with itself.
    void Images(uint[] swatches)
    {
        imageSide = ColorPicker.SwatchSide(dpi);
        HIMAGELIST next = ImageList_Create(imageSide, imageSide, IMAGELIST_CREATION_FLAGS.ILC_COLOR32, swatches.Length, 0);
        foreach (uint color in swatches)
        {
            HBITMAP bitmap = ColorPicker.Swatch(color, imageSide);
            ImageList_Add(next, bitmap, default);
            DeleteObject(bitmap);
        }
        SendMessage(list, LVM_SETIMAGELIST, LVSIL_SMALL, (nint)next.Value);
        if (!images.IsNull)
            ImageList_Destroy(images);
        images = next;
    }

    void LoadDetail(Settings settings)
    {
        if (Selected is not LanguageEntry entry)
            return;
        LanguageSettings language = shownLanguage = settings.Language(entry.Tag) ?? new LanguageSettings(entry.Tag);
        SetText(title, Strings.LanguageTitle(entry.Installed ? entry.Name : Strings.NotInstalled(entry.Name), entry.Layouts));
        for (int i = 0; i < inputs.Length; i++)
        {
            LanguageRow row = Schema.LanguageRows[i];
            HWND input = inputs[i];
            switch (row.Kind)
            {
                case SettingKind.Color:
                    swatch.Show(input, colors[selected], dpi);
                    SendMessage(autos[i], BM_SETCHECK, row.IsDefault(language) ? 1u : 0u, 0);
                    break;
                case SettingKind.Text:
                    // a space typed after the text stays while the text is the same
                    if (SettingsForm.Text(input).Trim() != row.Text!(language))
                        SetText(input, row.Text!(language));
                    SetText(hints[i], Strings.HintLanguageText(entry.Layout.Code));
                    break;
                case SettingKind.Switch:
                    SendMessage(input, BM_SETCHECK, row.Checked(language) ? 1u : 0u, 0);
                    break;
                case SettingKind.Choice:
                    string country = entry.Layout.Country, auto = Flags.Find(country) >= 0
                        ? Strings.FlagAutomatic(CountryName(country)) : Strings.FlagAutomaticNone;
                    if (auto != autoFlag)
                    {
                        // the list is open only while it has the focus, and then this language stays selected
                        SendMessage(input, CB_DELETESTRING, 0, 0);
                        fixed (char* text = auto)
                            SendMessage(input, CB_INSERTSTRING, 0, (nint)text);
                        autoFlag = auto;
                    }
                    SendMessage(input, CB_SETCURSEL, (nuint)FlagIndex(language, countries ?? []), 0);

                    break;
            }
        }
        SetText(note, SameColor(entries, colors, selected));
        EnableWindow(reset, settings.Language(entry.Tag) is not null);
        EnableWindow(resetAll, settings.Languages.Length > 0);
    }

    static void SetText(HWND control, string text)
    {
        if (SettingsForm.Text(control, 256) != text)
            SetWindowText(control, text);
    }

    // Typing waits for a pause, as in a number field.
    public bool Delayed(int id, uint code) =>
        !loading && code == EN_CHANGE && id - IdRowFirst is int i && i >= 0 && i < inputs.Length
        && Schema.LanguageRows[i].Kind == SettingKind.Text;

    // The change as a function of the settings in force, as SettingsForm.Edited; null when the message is not the
    // user's change of the selected language, or the color picker was cancelled.
    public Func<Settings, Settings>? Edited(int id, uint code)
    {
        if (loading)
            return null;
        if (id == IdResetAll)
            return code == BN_CLICKED ? LanguageSettings.WithoutAny : null;
        if (Selected is not LanguageEntry entry)
            return null;
        string tag = entry.Tag;
        if (id == IdReset)
            return code == BN_CLICKED ? settings => LanguageSettings.Without(settings, tag) : null;
        bool auto = id >= IdAutoFirst;
        int i = id - (auto ? IdAutoFirst : IdRowFirst);
        if (i < 0 || i >= inputs.Length || inputs[i].IsNull)
            return null;
        LanguageRow row = Schema.LanguageRows[i];
        HWND input = inputs[i];
        switch (row.Kind)
        {
            case SettingKind.Color when code == BN_CLICKED:
                // unchecking "Automatic" keeps the color it showed, now as the language's own
                int? color = !auto ? ColorPicker.Pick(parent, colors[selected])
                    : SendMessage(autos[i], BM_GETCHECK, 0, 0) != 0 ? -1 : (int)colors[selected];
                return color is int value ? settings => LanguageSettings.With(settings, tag, l => row.Field!(l) = value)
                    : null;
            case SettingKind.Text when code == EN_CHANGE:
                string text = SettingsForm.Text(input);
                return settings => LanguageSettings.With(settings, tag, l => row.Text!(l) = text);
            case SettingKind.Switch when code == BN_CLICKED:
                int check = row.FromCheck(SendMessage(input, BM_GETCHECK, 0, 0) != 0);
                return settings => LanguageSettings.With(settings, tag, l => row.Field!(l) = check);
            case SettingKind.Choice when code == CBN_SELCHANGE:
                int index = (int)SendMessage(input, CB_GETCURSEL, 0, 0).Value;
                string[] list = countries ?? [];
                return index < 0 ? null : settings => LanguageSettings.With(settings, tag, l => SetFlag(l, index, list));
        }
        return null;
    }

    // The list's notices: its custom draw grays a language not installed; chosen tells that the user selected another.
    public LRESULT Notify(NMHDR* header, out bool chosen)
    {
        chosen = false;
        if (header->code == NM_CUSTOMDRAW)
        {
            var draw = (NMLVCUSTOMDRAW*)header;
            if (draw->nmcd.dwDrawStage == NMCUSTOMDRAW_DRAW_STAGE.CDDS_PREPAINT)
                return (LRESULT)(nint)CDRF_NOTIFYITEMDRAW;
            if (draw->nmcd.dwDrawStage == NMCUSTOMDRAW_DRAW_STAGE.CDDS_ITEMPREPAINT && draw->nmcd.dwItemSpec < (nuint)entries.Length
                && !entries[(int)draw->nmcd.dwItemSpec].Installed)
                draw->clrText = new COLORREF(GetSysColor(SYS_COLOR_INDEX.COLOR_GRAYTEXT));
            return default;
        }
        if (header->code != LVN_ITEMCHANGED)
            return default;
        var change = (NMLISTVIEW*)header;
        if ((change->uNewState & (uint)LIST_VIEW_ITEM_STATE_FLAGS.LVIS_SELECTED) == 0
            || (change->uOldState & (uint)LIST_VIEW_ITEM_STATE_FLAGS.LVIS_SELECTED) != 0 || change->iItem < 0)
            return default;
        selected = change->iItem;
        chosen = !loading;
        return default;
    }

    // A text or a check box on the page, which takes the page's color.
    public bool OnPage(HWND control)
    {
        if (control == title || control == note || control == keep)
            return true;
        for (int i = 0; i < inputs.Length; i++)
            if (control == labels[i] || control == hints[i] || control == autos[i]
                || control == inputs[i] && Schema.LanguageRows[i].Kind == SettingKind.Switch)
                return true;
        return false;
    }

    public bool KeepChecked => SendMessage(keep, BM_GETCHECK, 0, 0) != 0;

    public void Keep(bool on) => SendMessage(keep, BM_SETCHECK, on ? 1u : 0u, 0);

    // After the controls are gone.
    public void Free() => swatch.Free();
}
