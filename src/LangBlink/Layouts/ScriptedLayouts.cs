namespace LangBlink.Layouts;

// Stands in for LayoutReader under --simulate, so everything after the read runs unattended; it produces no input of
// any kind. The readings start at the last language, so the first change goes to the first.
internal sealed class ScriptedLayouts
{
    // One pretend window, so each step is the user's switch rather than a window change.
    const nint Window = 1;

    readonly nint[] layouts;
    ulong start;
    bool started;

    // CommandLine has checked that each step is a change; a KLID of 0 means the language's own layout.
    public ScriptedLayouts(ReadOnlySpan<ushort> languages, uint everyMs, uint count, ReadOnlySpan<uint> klids = default)
    {
        layouts = new nint[languages.Length];
        for (int i = 0; i < languages.Length; i++)
            layouts[i] = i < klids.Length && klids[i] != 0 ? LayoutNames.Hkl(languages[i], klids[i])
                : LayoutOf(languages[i]);
        EveryMs = everyMs == 0 ? Tuning.ScriptEveryMs : everyMs;
        Count = count == 0 ? (uint)languages.Length : count;
    }

    public uint EveryMs { get; }

    // The script's layouts once each in their order, which stand in for Windows' list.
    public InputLayout[] Installed()
    {
        var list = new List<InputLayout>();
        foreach (nint hkl in layouts)
            if (!list.Exists(layout => layout.Hkl == hkl))
                list.Add(LayoutNames.For(hkl));
        return [.. list];
    }

    // Changes in all.
    public uint Count { get; }

    // The language's own layout, the one Windows gives it by default: the language id in both words.
    public static nint LayoutOf(ushort language) => (nint)((uint)language << 16 | language);

    public nint Read(ulong now, out nint foreground)
    {
        foreground = Window;
        ulong step = Step(now);
        return layouts[step == 0 ? layouts.Length - 1 : (int)((step - 1) % (ulong)layouts.Length)];
    }

    // A step counts as input, so the run polls at the active pace and idles a minute after the last change.
    public uint IdleMs(ulong now)
    {
        ulong step = Step(now);
        return (uint)Math.Min(now - start - step * EveryMs, uint.MaxValue);
    }

    // The script's clock starts with its first use.
    ulong Step(ulong now)
    {
        if (!started)
        {
            start = now;
            started = true;
        }
        return Math.Min((now - start) / EveryMs, Count);
    }
}
