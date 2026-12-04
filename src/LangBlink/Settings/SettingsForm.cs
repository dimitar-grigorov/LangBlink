using System.Drawing;
using LangBlink.Platform;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Controls;
using Windows.Win32.UI.WindowsAndMessaging;
using static Windows.Win32.PInvoke;

namespace LangBlink.Settings;

// One line of a tab's page: a group's title, or a setting.
internal sealed class FormLine(int tab, int y, int height, string text, SettingRow? row, int index)
{
    public int Tab => tab;
    // The top edge in the page and the height with a hint, at 96 DPI.
    public int Y => y;
    public int Height => height;
    // The title, or the setting's label with its mnemonic.
    public string Text { get; set; } = text;
    // Null for a title.
    public SettingRow? Row => row;
    // The setting's place in Schema.Rows, -1 for a title.
    public int Index => index;
}

// The rows of the settings window's tabs, built from the schema: a check box for a switch, an edit with an up-down
// for a number, a combo box for a choice. What the lines are, where they go and what a control's value means are
// pure functions; the instance holds the controls.
internal sealed unsafe class SettingsForm
{
    // A setting's control (check box, edit or combo box) has this id plus the setting's place in Schema.Rows, which
    // tools/WinTest addresses it by; the button of a row has IdButtonFirst plus the same place.
    public const int IdFirst = 200, IdButtonFirst = 300;

    // The page at 96 DPI: a title, then its rows indented, each a label and a field or one check box.
    const int RowHeight = 23, RowGap = 6, SwitchGap = 1, TitleHeight = 22, GroupGap = 12;
    const int Indent = 12, LabelWidth = 150, EditWidth = 64, UnitGap = 6, UnitWidth = 90, ChoiceWidth = 210;
    // a text beside an edit starts this much lower to share its base line; a combo box's height is its open list's
    const int TextDrop = 4, TextHeight = 17, ListHeight = 200;
    // a hint is two lines of text under its row; a row's button ends at the page's right edge
    const int HintGap = 4, HintHeight = 32, ButtonWidth = 120;
    public const int PageWidth = Indent + LabelWidth + ChoiceWidth;

    // The lines of every tab in creation order, which is the tab order. autostart: whether "Start with Windows" has
    // a row; others: texts on every tab, whose mnemonics the labels leave alone.
    public static FormLine[] Plan(bool autostart, string others = "")
    {
        var lines = new List<FormLine>();
        SettingRow? last = null;
        int tab = -1, y = 0, height = 0;
        for (int i = 0; i < Schema.Rows.Length; i++)
        {
            SettingRow row = Schema.Rows[i];
            // the one setting kept outside the key is the Run value, which a profile neither reads nor writes
            if (!row.Stored && !autostart)
                continue;
            bool newTab = last is null || row.Tab != last.Tab, newGroup = newTab || row.Group != last!.Group;
            if (newTab)
            {
                tab++;
                y = 0;
            }
            else if (newGroup)
                y += height + GroupGap;
            else
                // check boxes stack closely, fields get air between them
                y += height + (row.Kind == SettingKind.Switch && last!.Kind == SettingKind.Switch ? SwitchGap : RowGap);
            if (newGroup)
            {
                lines.Add(new FormLine(tab, y, TitleHeight, row.Group, null, -1));
                y += TitleHeight;
            }
            height = RowHeight + (row.Hint.Length > 0 ? HintGap + HintHeight : 0);
            lines.Add(new FormLine(tab, y, height, row.Label, row, i));
            last = row;
        }
        for (int t = 0; t <= tab; t++)
        {
            var labels = new List<string>();
            // the buttons of the tab's rows keep their own mnemonics
            string taken = others;
            foreach (FormLine line in lines)
                if (line.Tab == t && line.Row is not null)
                {
                    labels.Add(line.Text);
                    taken += line.Row.Button;
                }
            string[] marked = Mnemonics(labels, taken);
            int next = 0;
            foreach (FormLine line in lines)
                if (line.Tab == t && line.Row is not null)
                    line.Text = marked[next++];
        }
        return [.. lines];
    }

    // The height of the tallest tab's lines, at 96 DPI.
    public static int PageHeight(FormLine[] lines)
    {
        int height = 0;
        foreach (FormLine line in lines)
            height = Math.Max(height, line.Y + line.Height);
        return height;
    }

    // Each label with "&" before its mnemonic: the first letter no earlier label and none of the others took, a
    // word's first letter before one inside a word. A label left without a free letter stays as it is.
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

    // The number an edit's text means for a setting; null while it is none within the limits, as halfway through
    // typing one.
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

    // A choice's list for a value: the choices this build offers, and for a number they do not name its own entry
    // before the first larger one.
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

    // The entry that holds a value, -1 when none does.
    public static int IndexOf(SettingChoice[] entries, int value)
    {
        for (int i = 0; i < entries.Length; i++)
            if (entries[i].Value == value)
                return i;
        return -1;
    }

    // The value of the selected entry; null for no selection.
    public static int? FromIndex(SettingChoice[] entries, int index) =>
        index >= 0 && index < entries.Length ? entries[index].Value : null;

    // Whether a row can be changed: not while its setting has no effect.
    public static bool Enabled(SettingRow row, Settings settings) => row.UsedWhen is null || row.UsedWhen(settings);

    // The setting whose button a message to the window reports as pressed; null when it is no such message.
    public static SettingRow? Pressed(int id, uint code)
    {
        int index = id - IdButtonFirst;
        return code == BN_CLICKED && index >= 0 && index < Schema.Rows.Length && Schema.Rows[index].Button.Length > 0
            ? Schema.Rows[index] : null;
    }

    // The windows of one line. A title has only the label, a check box only the input.
    sealed class Controls
    {
        public HWND Label, Input, Spin, Unit, Button, Hint;
        public SettingChoice[] Entries = [];
    }

    readonly HWND parent;
    readonly FormLine[] lines;
    readonly Controls[] controls;
    // while the form writes into its controls, their change messages are not the user's
    bool loading;

    // Creates the controls, hidden and without a place, as children of the window.
    public SettingsForm(HWND parent, bool autostart, string others)
    {
        this.parent = parent;
        lines = Plan(autostart, others);
        controls = new Controls[lines.Length];
        for (int i = 0; i < lines.Length; i++)
        {
            FormLine line = lines[i];
            Controls c = controls[i] = new Controls();
            int id = IdFirst + line.Index;
            switch (line.Row?.Kind)
            {
                case null:
                    c.Label = Child("STATIC", line.Text, 0);
                    break;
                case SettingKind.Switch:
                    c.Input = Child("BUTTON", line.Text, WINDOW_STYLE.WS_TABSTOP | (WINDOW_STYLE)BS_AUTOCHECKBOX, id);
                    break;
                case SettingKind.Number:
                    SettingRow row = line.Row;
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
                case SettingKind.Choice:
                    c.Label = Child("STATIC", line.Text, 0);
                    c.Input = Child("COMBOBOX", "", WINDOW_STYLE.WS_TABSTOP | WINDOW_STYLE.WS_VSCROLL
                        | (WINDOW_STYLE)CBS_DROPDOWNLIST, id);
                    break;
            }
            if (line.Row is { Button.Length: > 0 })
                c.Button = Child("BUTTON", line.Row.Button, WINDOW_STYLE.WS_TABSTOP, IdButtonFirst + line.Index);
            if (line.Row is { Hint.Length: > 0 })
                c.Hint = Child("STATIC", line.Row.Hint, 0);
        }
    }

    public int PageHeight() => PageHeight(lines);

    HWND Child(string className, string text, WINDOW_STYLE style, int id = 0, WINDOW_EX_STYLE exStyle = 0) =>
        CreateWindowEx(exStyle, className, text, WINDOW_STYLE.WS_CHILD | style, 0, 0, 0, 0, parent, (HMENU)(nint)id,
            Window.Module, null);

    // Places the controls for a DPI; origin is the page's corner in the window.
    public void Layout(uint dpi, Point origin)
    {
        // an up-down may write its buddy's text when it takes it
        loading = true;
        for (int i = 0; i < lines.Length; i++)
        {
            Controls c = controls[i];
            int y = lines[i].Y;
            switch (lines[i].Row?.Kind)
            {
                case null:
                    Place(c.Label, 0, y, PageWidth, TextHeight);
                    break;
                case SettingKind.Switch:
                    Place(c.Input, Indent, y, PageWidth - Indent - (c.Button.IsNull ? 0 : ButtonWidth + UnitGap), RowHeight);
                    break;
                case SettingKind.Number:
                    Place(c.Label, Indent, y + TextDrop, LabelWidth, TextHeight);
                    Place(c.Input, Indent + LabelWidth, y, EditWidth, RowHeight);
                    // the up-down moves into the edit's right edge when told its buddy again
                    SendMessage(c.Spin, UDM_SETBUDDY, (nuint)(nint)c.Input.Value, 0);
                    Place(c.Unit, Indent + LabelWidth + EditWidth + UnitGap, y + TextDrop, UnitWidth, TextHeight);
                    break;
                case SettingKind.Choice:
                    Place(c.Label, Indent, y + TextDrop, LabelWidth, TextHeight);
                    Place(c.Input, Indent + LabelWidth, y, ChoiceWidth, ListHeight);
                    break;
            }
            if (!c.Button.IsNull)
                Place(c.Button, PageWidth - ButtonWidth, y, ButtonWidth, RowHeight);
            if (!c.Hint.IsNull)
                Place(c.Hint, Indent, y + RowHeight + HintGap, PageWidth - Indent, HintHeight);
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
            if (lines[i].Row is null)
                SendMessage(controls[i].Label, WM_SETFONT, (nuint)(nint)font.Value, 1);
    }

    // Shows one tab's lines and hides the others'; hidden controls drop out of the tab order.
    public void ShowTab(int tab)
    {
        for (int i = 0; i < lines.Length; i++)
        {
            SHOW_WINDOW_CMD show = lines[i].Tab == tab ? SHOW_WINDOW_CMD.SW_SHOWNA : SHOW_WINDOW_CMD.SW_HIDE;
            Controls c = controls[i];
            Each(c, control => ShowWindow(control, show));
        }
    }

    // Writes the settings into the controls, a control that shows the value already left alone, and disables the
    // rows that have no effect.
    public void Load(Settings settings)
    {
        loading = true;
        for (int i = 0; i < lines.Length; i++)
        {
            if (lines[i].Row is not SettingRow row)
                continue;
            Controls c = controls[i];
            int value = row.Field(settings);
            switch (row.Kind)
            {
                case SettingKind.Switch:
                    SendMessage(c.Input, BM_SETCHECK, value != 0 ? 1u : 0u, 0);
                    break;
                // 25 typed as 025 stays as typed
                case SettingKind.Number when FromText(row, Text(c.Input)) != value:
                    SetWindowText(c.Input, value.ToString());
                    break;
                case SettingKind.Choice:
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
                    break;
            }
            bool enabled = Enabled(row, settings);
            Each(c, control => EnableWindow(control, enabled));
        }
        loading = false;
    }

    // The settings after a control's message to the window: null when it is not the user's change of a setting, or
    // the control holds no value, as an edit halfway through typing.
    public Settings? Edited(int id, uint code, Settings current)
    {
        if (loading)
            return null;
        for (int i = 0; i < lines.Length; i++)
        {
            if (lines[i].Row is not SettingRow row || lines[i].Index != id - IdFirst)
                continue;
            HWND input = controls[i].Input;
            int? value = null;
            if (row.Kind == SettingKind.Switch && code == BN_CLICKED)
                value = SendMessage(input, BM_GETCHECK, 0, 0) != 0 ? 1 : 0;
            else if (row.Kind == SettingKind.Number && code == EN_CHANGE)
                value = FromText(row, Text(input));
            else if (row.Kind == SettingKind.Choice && code == CBN_SELCHANGE)
                value = FromIndex(controls[i].Entries, (int)SendMessage(input, CB_GETCURSEL, 0, 0).Value);
            if (value is not int changed)
                return null;
            Settings next = current.Copy();
            row.Field(next) = changed;
            return next;
        }
        return null;
    }

    // Whether a control is drawn on the page's background: a text or a check box, not a field.
    public bool OnPage(HWND control)
    {
        for (int i = 0; i < lines.Length; i++)
        {
            Controls c = controls[i];
            if (control == c.Label || control == c.Unit || control == c.Hint
                || control == c.Input && lines[i].Row?.Kind == SettingKind.Switch)
                return true;
        }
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
    }

    static string Text(HWND control)
    {
        char* text = stackalloc char[16];
        return new string(text, 0, GetWindowText(control, text, 16));
    }
}
