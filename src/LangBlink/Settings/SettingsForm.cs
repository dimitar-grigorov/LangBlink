using System.Drawing;
using LangBlink.Platform;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Controls;
using Windows.Win32.UI.WindowsAndMessaging;
using static Windows.Win32.PInvoke;

namespace LangBlink.Settings;

// A line of links of the window's own, placed after a schema row. An empty group starts a group without a title.
internal sealed class FormExtra(string after, string group, string text)
{
    public string After => after;
    public string Group => group;
    public string Text => text;
}

// One line of a tab's page: a group's title, a setting, or an extra.
internal sealed class FormLine(int tab, int y, int height, string text, SettingRow? row, int index, FormExtra? extra = null)
{
    public int Tab => tab;
    // At 96 DPI; the height takes in a hint.
    public int Y => y;
    public int Height => height;
    // The title, the setting's label with its mnemonic, or the extra's text.
    public string Text { get; set; } = text;
    // Null for a title or an extra.
    public SettingRow? Row => row;
    // The setting's place in Schema.Rows, or the extra's in SettingsForm.Extras; -1 for a title.
    public int Index => index;
    public FormExtra? Extra => extra;
    public bool IsTitle => row is null && extra is null;
    public bool IsCheckBox => row?.CheckBox ?? false;
}

// The rows of the settings window's tabs, built from the schema. Where the lines go and what a control's value means
// are pure functions; the instance holds the controls.
internal sealed unsafe class SettingsForm
{
    // Plus the setting's place in Schema.Rows, or the extra's in Extras, which tools/WinTest addresses the controls by.
    public const int IdFirst = 200, IdButtonFirst = 300, IdExtraFirst = 400;
    public const int IdProblemLinks = IdExtraFirst, IdAbout = IdExtraFirst + 1;

    // The window's own lines; the ids above follow this order.
    public static readonly FormExtra[] Extras =
    [
        new("DiagnosticLog", Strings.GroupTroubleshooting, Strings.ProblemLinks),
        new("DiagnosticLog", "", Strings.About(BuildInfo.Version)),
    ];

    // At 96 DPI, for the Languages page too. Compact spacing is for a work area too low for the window, as 1080p at
    // 175 %.
    public const int RowHeight = 23, SwitchGap = 1, LinksHeight = 18;
    public const int Indent = 12, EditWidth = 64, UnitGap = 6, UnitWidth = 90, PageWidth = 402;
    // TextDrop puts a text beside an edit on its base line; a combo box's height is its open list's.
    public const int TextDrop = 4, TextHeight = 17, ListHeight = 200;
    // A hint is one line; a list's button ("Check now") is narrower than a check box's.
    public const int HintHeight = TextHeight, ButtonWidth = 120, ChoiceButtonWidth = 84;
    // Windows' layout guidelines put a label 5 relative pixels before its control. Beside the text: a list's arrow and
    // edges, a check box's box, a button's edges.
    public const int LabelGap = 5, ListChrome = 32, CheckChrome = 24, ButtonPadding = 24;
    // A color button's swatch, a small icon (ColorPicker.SwatchSide) and the gap to the text.
    public const int SwatchWidth = 16 + 4;

    public readonly record struct Spacing(int RowGap, int TitleHeight, int GroupGap, int HintGap);
    static readonly Spacing Normal = new(6, 22, 12, 4), Compact = new(3, 19, 6, 2);

    public static Spacing SpacingFor(bool compact) => compact ? Compact : Normal;

    // In creation order, which is the tab order. others: texts on every tab, whose mnemonics the labels leave alone.
    public static FormLine[] Plan(bool autostart, string others = "", bool compact = false)
    {
        Spacing space = SpacingFor(compact);
        var lines = new List<FormLine>();
        // the previous line's tab, group, height and whether it was a check box
        int tab = -1, y = 0, height = 0;
        string? group = null;
        bool lastCheck = false;
        void Add(string tabName, string lineGroup, bool check, int lineHeight, Func<int, int, FormLine> make)
        {
            int t = Array.IndexOf(Schema.Tabs, tabName);
            bool newTab = t != tab, newGroup = newTab || lineGroup != group;
            if (newTab)
            {
                tab = t;
                y = 0;
            }
            else if (newGroup)
                y += height + space.GroupGap;
            else
                // check boxes stack closely, fields get air between them
                y += height + (check && lastCheck ? SwitchGap : space.RowGap);
            if (newGroup && lineGroup.Length > 0)
            {
                lines.Add(new FormLine(tab, y, space.TitleHeight, lineGroup, null, -1));
                y += space.TitleHeight;
            }
            lines.Add(make(tab, y));
            (group, height, lastCheck) = (lineGroup, lineHeight, check);
        }
        for (int i = 0; i < Schema.Rows.Length; i++)
        {
            SettingRow row = Schema.Rows[i];
            // the one setting kept outside the key is the Run value, which a profile neither reads nor writes
            if (row.Stored || autostart)
            {
                int index = i;
                Add(row.Tab, row.Group, row.CheckBox, RowHeight + (row.Hint.Length > 0 ? space.HintGap + HintHeight : 0),
                    (t, top) => new FormLine(t, top, RowHeight + (row.Hint.Length > 0 ? space.HintGap + HintHeight : 0),
                        row.Label, row, index));
            }
            for (int e = 0; e < Extras.Length; e++)
                if (Extras[e].After == row.Name && row.Stored)
                {
                    FormExtra extra = Extras[e];
                    int index = e;
                    Add(row.Tab, extra.Group, false, LinksHeight,
                        (t, top) => new FormLine(t, top, LinksHeight, extra.Text, null, index, extra));
                }
        }
        for (int t = 0; t < Schema.Tabs.Length; t++)
        {
            var labels = new List<string>();
            // the buttons of the tab's rows keep their own mnemonics
            string taken = others;
            foreach (FormLine line in lines)
                if (line.Tab == t && Mnemonic(line))
                {
                    labels.Add(line.Text);
                    taken += line.Row?.Button;
                }
            string[] marked = Mnemonics(labels, taken);
            int next = 0;
            foreach (FormLine line in lines)
                if (line.Tab == t && Mnemonic(line))
                    line.Text = marked[next++];
        }
        return [.. lines];
    }

    // A link has no mnemonic.
    static bool Mnemonic(FormLine line) => line.Row is not null;

    // The height of the tallest tab's lines, at 96 DPI.
    public static int PageHeight(FormLine[] lines)
    {
        int height = 0;
        foreach (FormLine line in lines)
            height = Math.Max(height, line.Y + line.Height);
        return height;
    }

    // A tab's label column, its longest label plus the gap, and the width its lists and color buttons share; at 96 DPI.
    public readonly record struct Columns(int Label, int Field);

    // width: a text's width in the window's font, at 96 DPI.
    public static Columns[] Measure(FormLine[] lines, Func<string, int> width)
    {
        var columns = new Columns[Schema.Tabs.Length];
        foreach (FormLine line in lines)
        {
            if (line.Row is not SettingRow row || row.CheckBox)
                continue;
            int field = row.Kind == SettingKind.Choice ? ListWidth(row, width)
                : row.Kind == SettingKind.Color ? ColorButtonWidth(width) : 0;
            Columns had = columns[line.Tab];
            columns[line.Tab] = new(Math.Max(had.Label, LabelColumn([line.Text], width)), Math.Max(had.Field, field));
        }
        return columns;
    }

    public static int LabelColumn(IEnumerable<string> labels, Func<string, int> width)
    {
        int widest = 0;
        foreach (string label in labels)
            widest = Math.Max(widest, width(label.Replace("&", "")));
        return widest + LabelGap;
    }

    // The widest entry, also of a number the list names only when it holds it, as "Every 60 days".
    public static int ListWidth(SettingRow row, Func<string, int> width)
    {
        int widest = row.AnyInRange && row.OtherLabel is not null ? width(row.OtherLabel(row.Max)) : 0;
        foreach (SettingChoice choice in row.Choices)
            if (choice.Available)
                widest = Math.Max(widest, width(choice.Label));
        return widest + ListChrome;
    }

    // The swatch beside "Change...".
    public static int ColorButtonWidth(Func<string, int> width) =>
        SwatchWidth + width(Strings.ButtonChangeColor) + ButtonPadding;

    // A field from the label column on, as wide as its content but within the page; reserve: what follows it.
    public static int FieldWidth(Columns columns, int content, int reserve) =>
        Math.Min(content, PageWidth - Indent - columns.Label - reserve);

    // A word's first free letter before one inside a word; a label without a free letter stays as it is.
    public static string[] Mnemonics(IReadOnlyList<string> labels, string others = "")
    {
        string used = "";
        for (int i = 0; i + 1 < others.Length; i++)
            if (others[i] == '&')
                used += char.ToUpperInvariant(others[i + 1]);
        var marked = new string[labels.Count];
        for (int n = 0; n < labels.Count; n++)
        {
            string label = labels[n];
            int at = -1;
            for (int pass = 0; pass < 2 && at < 0; pass++)
                for (int i = 0; i < label.Length && at < 0; i++)
                    if (char.IsAsciiLetter(label[i]) && (pass == 1 || i == 0 || label[i - 1] == ' ')
                        && !used.Contains(char.ToUpperInvariant(label[i])))
                        at = i;
            if (at >= 0)
                used += char.ToUpperInvariant(label[at]);
            marked[n] = at < 0 ? label : label.Insert(at, "&");
        }
        return marked;
    }

    // Null while the text is no number within the limits, as halfway through typing one.
    public static int? FromText(SettingRow row, string text)
    {
        if (text.Length is 0 or > 9)
            return null;
        int value = 0;
        foreach (char c in text)
        {
            if (c is < '0' or > '9')
                return null;
            value = value * 10 + (c - '0');
        }
        return value >= row.Min && value <= row.Max ? value : null;
    }

    // A number the choices do not name gets its own entry before the first larger one.
    public static SettingChoice[] Entries(SettingRow row, int value)
    {
        var entries = new List<SettingChoice>();
        bool named = false;
        foreach (SettingChoice choice in row.Choices)
            if (choice.Available)
            {
                entries.Add(choice);
                named |= choice.Value == value;
            }
        if (!named && row.AnyInRange && row.OtherLabel is not null)
        {
            int at = 0;
            while (at < entries.Count && entries[at].Value < value)
                at++;
            entries.Insert(at, new SettingChoice(value, row.OtherLabel(value)));
        }
        return [.. entries];
    }

    public static int IndexOf(SettingChoice[] entries, int value)
    {
        for (int i = 0; i < entries.Length; i++)
            if (entries[i].Value == value)
                return i;
        return -1;
    }

    public static int? FromIndex(SettingChoice[] entries, int index) =>
        index >= 0 && index < entries.Length ? entries[index].Value : null;

    public static bool Enabled(SettingRow row, Settings settings) => row.UsedWhen is null || row.UsedWhen(settings);

    public static SettingRow? Pressed(int id, uint code)
    {
        int index = id - IdButtonFirst;
        return code == BN_CLICKED && index >= 0 && index < Schema.Rows.Length && Schema.Rows[index].Button.Length > 0
            ? Schema.Rows[index] : null;
    }

    // A link reports a click and Enter alike as NM_CLICK.
    public static SettingRow? Linked(int id, uint code)
    {
        int index = id - IdButtonFirst;
        return code == NM_CLICK && index >= 0 && index < Schema.Rows.Length && Schema.Rows[index].HintLinks
            ? Schema.Rows[index] : null;
    }

    // A title has only the label, a check box only the input. A color's input is its swatch button, Auto its
    // "Automatic" check box.
    sealed class Controls
    {
        public HWND Label, Input, Spin, Unit, Button, Hint, Auto;
        public SettingChoice[] Entries = [];
        public Swatch Swatch;
    }

    readonly HWND parent;
    readonly bool autostart;
    readonly string others;
    FormLine[] lines;
    Columns[] columns = new Columns[Schema.Tabs.Length];
    readonly Controls[] controls;
    // while the form writes into its controls, their change messages are not the user's
    bool loading;
    uint dpi = Dpi.Standard;

    // The controls start hidden and without a place.
    public SettingsForm(HWND parent, bool autostart, string others)
    {
        this.parent = parent;
        this.autostart = autostart;
        this.others = others;
        lines = Plan(autostart, others);
        controls = new Controls[lines.Length];
        for (int i = 0; i < lines.Length; i++)
        {
            FormLine line = lines[i];
            Controls c = controls[i] = new Controls();
            if (line.Extra is not null)
            {
                c.Input = Child(WC_LINK, line.Text, WINDOW_STYLE.WS_TABSTOP, IdExtraFirst + line.Index);
                continue;
            }
            int id = IdFirst + line.Index;
            switch (line.Row)
            {
                case null:
                    c.Label = Child("STATIC", line.Text, 0);
                    break;
                case { CheckBox: true }:
                    c.Input = Child("BUTTON", line.Text, WINDOW_STYLE.WS_TABSTOP | (WINDOW_STYLE)BS_AUTOCHECKBOX, id);
                    break;
                case { Kind: SettingKind.Number } row:
                    c.Label = Child("STATIC", line.Text, 0);
                    c.Input = Child("EDIT", "", WINDOW_STYLE.WS_TABSTOP | (WINDOW_STYLE)(ES_NUMBER | ES_AUTOHSCROLL), id,
                        WINDOW_EX_STYLE.WS_EX_CLIENTEDGE);
                    SendMessage(c.Input, EM_SETLIMITTEXT, (nuint)row.Max.ToString().Length, 0);
                    c.Spin = Child(UPDOWN_CLASS, "", (WINDOW_STYLE)(UDS_SETBUDDYINT | UDS_ALIGNRIGHT | UDS_ARROWKEYS
                        | UDS_NOTHOUSANDS));
                    SendMessage(c.Spin, UDM_SETRANGE32, (nuint)row.Min, row.Max);
                    var step = new UDACCEL { nSec = 0, nInc = (uint)row.Step };
                    SendMessage(c.Spin, UDM_SETACCEL, 1, (nint)(&step));
                    c.Unit = Child("STATIC", row.Unit, 0);
                    break;
                case { Kind: SettingKind.Color } row:
                    c.Label = Child("STATIC", line.Text, 0);
                    c.Input = Child("BUTTON", Strings.ButtonChangeColor, WINDOW_STYLE.WS_TABSTOP, id);
                    if (row.AutoColor is not null)
                        c.Auto = Child("BUTTON", Strings.ColorAutomatic, WINDOW_STYLE.WS_TABSTOP
                            | (WINDOW_STYLE)BS_AUTOCHECKBOX, IdButtonFirst + line.Index);
                    break;
                default:
                    c.Label = Child("STATIC", line.Text, 0);
                    c.Input = Child("COMBOBOX", "", WINDOW_STYLE.WS_TABSTOP | WINDOW_STYLE.WS_VSCROLL
                        | (WINDOW_STYLE)CBS_DROPDOWNLIST, id);
                    break;
            }
            if (line.Row is { Button.Length: > 0 })
                c.Button = Child("BUTTON", line.Row.Button, WINDOW_STYLE.WS_TABSTOP, IdButtonFirst + line.Index);
            // a link is reached with Tab and pressed with Enter; it has the button's id, as the row has one or the other
            if (line.Row is { Hint.Length: > 0 })
                c.Hint = line.Row.HintLinks ? Child(WC_LINK, line.Row.Hint, WINDOW_STYLE.WS_TABSTOP, IdButtonFirst + line.Index)
                    : Child("STATIC", line.Row.Hint, 0);
        }
    }

    public int PageHeight() => PageHeight(lines);

    // The same lines, closer together or back to normal; the next Layout places the controls.
    public void Space(bool compact) => lines = Plan(autostart, others, compact);

    // In the font the window just set; the next Layout uses it.
    public void Measure(Func<string, int> width) => columns = Measure(lines, width);

    HWND Child(string className, string text, WINDOW_STYLE style, int id = 0, WINDOW_EX_STYLE exStyle = 0) =>
        CreateWindowEx(exStyle, className, text, WINDOW_STYLE.WS_CHILD | style, 0, 0, 0, 0, parent, (HMENU)(nint)id,
            Window.Module, null);

    // origin is the page's corner in the window.
    public void Layout(uint dpi, Point origin)
    {
        this.dpi = dpi;
        // an up-down may write its buddy's text when it takes it
        loading = true;
        for (int i = 0; i < lines.Length; i++)
        {
            Controls c = controls[i];
            FormLine line = lines[i];
            Columns column = columns[line.Tab];
            int y = line.Y, field = Indent + column.Label, labelWidth = column.Label - LabelGap;
            if (line.IsTitle)
                Place(c.Label, 0, y, PageWidth, TextHeight);
            else if (line.Extra is not null)
                Place(c.Input, Indent, y, PageWidth - Indent, line.Height);
            else if (line.IsCheckBox)
            {
                Place(c.Input, Indent, y, PageWidth - Indent - (c.Button.IsNull ? 0 : ButtonWidth + UnitGap), RowHeight);
                if (!c.Button.IsNull)
                    Place(c.Button, PageWidth - ButtonWidth, y, ButtonWidth, RowHeight);
            }
            else if (line.Row!.Kind == SettingKind.Number)
            {
                Place(c.Label, Indent, y + TextDrop, labelWidth, TextHeight);
                Place(c.Input, field, y, EditWidth, RowHeight);
                // the up-down moves into the edit's right edge when told its buddy again
                SendMessage(c.Spin, UDM_SETBUDDY, (nuint)(nint)c.Input.Value, 0);
                Place(c.Unit, field + EditWidth + UnitGap, y + TextDrop, UnitWidth, TextHeight);
            }
            else
            {
                // a list or a color's button, with "Check now" or "Automatic" right after it
                bool color = line.Row.Kind == SettingKind.Color;
                HWND after = color ? c.Auto : c.Button;
                int width = FieldWidth(column, column.Field, after.IsNull ? 0 : ChoiceButtonWidth + UnitGap);
                Place(c.Label, Indent, y + TextDrop, labelWidth, TextHeight);
                Place(c.Input, field, y, width, color ? RowHeight : ListHeight);
                if (!after.IsNull)
                    Place(after, field + width + UnitGap, y, ChoiceButtonWidth, RowHeight);
            }
            if (!c.Hint.IsNull)
                Place(c.Hint, Indent, y + RowHeight + (line.Height - RowHeight - HintHeight), PageWidth - Indent, HintHeight);
        }
        loading = false;

        void Place(HWND control, int x, int y, int width, int height) =>
            SetWindowPos(control, default, origin.X + Dpi.Scale(x, dpi), origin.Y + Dpi.Scale(y, dpi),
                Dpi.Scale(width, dpi), Dpi.Scale(height, dpi),
                SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
    }

    // The titles' font, after the window gave every control its own.
    public void SetTitleFont(HFONT font)
    {
        for (int i = 0; i < lines.Length; i++)
            if (lines[i].IsTitle)
                SendMessage(controls[i].Label, WM_SETFONT, (nuint)(nint)font.Value, 1);
    }

    // Hidden controls drop out of the tab order.
    public void ShowTab(int tab)
    {
        for (int i = 0; i < lines.Length; i++)
        {
            SHOW_WINDOW_CMD show = lines[i].Tab == tab ? SHOW_WINDOW_CMD.SW_SHOWNA : SHOW_WINDOW_CMD.SW_HIDE;
            Controls c = controls[i];
            Each(c, control => ShowWindow(control, show));
        }
    }

    // A control that shows the value already is left alone; rows that have no effect are disabled.
    public void Load(Settings settings)
    {
        loading = true;
        for (int i = 0; i < lines.Length; i++)
        {
            if (lines[i].Row is not SettingRow row)
                continue;
            Controls c = controls[i];
            int value = row.Field(settings);
            if (row.CheckBox)
                SendMessage(c.Input, BM_SETCHECK, row.Checked(value) ? 1u : 0u, 0);
            // 25 typed as 025 stays as typed
            else if (row.Kind == SettingKind.Number && FromText(row, Text(c.Input)) != value)
                SetWindowText(c.Input, value.ToString());
            else if (row.Kind == SettingKind.Choice)
            {
                // the list is not filled again while it holds the value: it may be open
                if (IndexOf(c.Entries, value) < 0)
                {
                    c.Entries = Entries(row, value);
                    SendMessage(c.Input, CB_RESETCONTENT, 0, 0);
                    foreach (SettingChoice entry in c.Entries)
                        fixed (char* label = entry.Label)
                            SendMessage(c.Input, CB_ADDSTRING, 0, (nint)label);
                }
                SendMessage(c.Input, CB_SETCURSEL, (nuint)IndexOf(c.Entries, value), 0);
            }
            else if (row.Kind == SettingKind.Color)
            {
                c.Swatch.Show(c.Input, (uint)Shown(row, settings), dpi);
                if (!c.Auto.IsNull)
                    SendMessage(c.Auto, BM_SETCHECK, value < 0 ? 1u : 0u, 0);
            }
            bool enabled = Enabled(row, settings);
            Each(c, control => EnableWindow(control, enabled));
        }
        loading = false;
    }

    // The line whose input sent the change of its value: a check box's click, an edit's text, a list's selection, a
    // color's button or its "Automatic"; -1 for any other message.
    public static int Changed(FormLine[] lines, int id, uint code)
    {
        for (int i = 0; i < lines.Length; i++)
            if (lines[i].Row is SettingRow row && lines[i].Index == id - IdFirst)
                return row.CheckBox ? (code == BN_CLICKED ? i : -1) : row.Kind switch
                {
                    SettingKind.Number when code == EN_CHANGE => i,
                    SettingKind.Choice when code == CBN_SELCHANGE => i,
                    SettingKind.Color when code == BN_CLICKED => i,
                    _ => -1,
                };
            else if (lines[i].Row is { AutoColor: not null } && lines[i].Index == id - IdButtonFirst)
                return code == BN_CLICKED ? i : -1;
        return -1;
    }

    // The color a color row shows: its own, or the one -1 stands for.
    public static int Shown(SettingRow row, Settings settings) =>
        row.Field(settings) < 0 && row.AutoColor is not null ? row.AutoColor(settings) : row.Field(settings);

    // Typing waits for a pause (Tuning.EditApplyMs), so 25 does not apply 2 first; everything else applies at once.
    public static bool Delayed(FormLine[] lines, int id, uint code) =>
        Changed(lines, id, code) is int i && i >= 0 && lines[i].Row!.Kind == SettingKind.Number;

    public bool Delayed(int id, uint code) => !loading && Delayed(lines, id, code);

    // A copy with the row's new value; null while the control holds no value, as an edit halfway through a number.
    public static Settings? With(Settings current, SettingRow row, int? value)
    {
        if (value is not int changed)
            return null;
        Settings next = current.Copy();
        row.Field(next) = changed;
        return next;
    }

    // The change as a function of the settings in force, which the color picker's modal loop may have changed; null
    // when the message is not the user's change of a setting, or the control holds no value yet.
    public Func<Settings, Settings>? Edited(int id, uint code, Settings current)
    {
        int i = loading ? -1 : Changed(lines, id, code);
        if (i < 0)
            return null;
        SettingRow row = lines[i].Row!;
        HWND input = controls[i].Input;
        int? value = row.CheckBox ? row.FromCheck(SendMessage(input, BM_GETCHECK, 0, 0) != 0)
            : row.Kind == SettingKind.Number ? FromText(row, Text(input))
            : row.Kind == SettingKind.Choice ? FromIndex(controls[i].Entries, (int)SendMessage(input, CB_GETCURSEL, 0, 0).Value)
            // unchecking "Automatic" keeps the color it showed, now as the row's own
            : id != IdFirst + lines[i].Index ? (SendMessage(controls[i].Auto, BM_GETCHECK, 0, 0) != 0 ? -1 : Shown(row, current))
            : ColorPicker.Pick(parent, (uint)Shown(row, current));
        return value is null ? null : settings => With(settings, row, value)!;
    }

    // A text, a link or a check box, not a field.
    public bool OnPage(HWND control)
    {
        for (int i = 0; i < lines.Length; i++)
        {
            Controls c = controls[i];
            if (control == c.Label || control == c.Unit || control == c.Hint || control == c.Auto
                || control == c.Input && (lines[i].IsCheckBox || lines[i].Extra is not null))
                return true;
        }
        return false;
    }

    // Whether a message comes from one of the up-down buttons, whose arrows apply at once.
    public bool IsSpin(HWND control)
    {
        foreach (Controls c in controls)
            if (!c.Spin.IsNull && control == c.Spin)
                return true;
        return false;
    }

    static void Each(Controls c, Action<HWND> act)
    {
        if (!c.Label.IsNull)
            act(c.Label);
        if (!c.Input.IsNull)
            act(c.Input);
        if (!c.Spin.IsNull)
            act(c.Spin);
        if (!c.Unit.IsNull)
            act(c.Unit);
        if (!c.Button.IsNull)
            act(c.Button);
        if (!c.Hint.IsNull)
            act(c.Hint);
        if (!c.Auto.IsNull)
            act(c.Auto);
    }

    // After the controls are gone.
    public void Free()
    {
        foreach (Controls c in controls)
            c.Swatch.Free();
    }

    // A field's text; a longer one, as a title, is cut at most characters.
    public static string Text(HWND control, int most = 16)
    {
        char* text = stackalloc char[most];
        return new string(text, 0, GetWindowText(control, text, most));
    }
}
