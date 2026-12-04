namespace LangBlink.Layouts;

// Stands in for LayoutReader under --simulate, so everything after the read runs unattended. The readings start at
// the last language and move one step every EveryMs: the first change goes to the first language, then round the
// list, and after Count changes they stay. It produces no input of any kind.
internal sealed class ScriptedLayouts
{
    // One pretend window, so each step is the user's switch rather than a window change.
    const nint Window = 1;

    readonly nint[] layouts;
    ulong start;
    bool started;

    // Neighbours in the list differ, the last from the first too, so that each step is a change (CommandLine checks).
    public ScriptedLayouts(ReadOnlySpan<ushort> languages, uint everyMs, uint count)
    {
        layouts = new nint[languages.Length];
        for (int i = 0; i < languages.Length; i++)
            layouts[i] = LayoutOf(languages[i]);
        EveryMs = everyMs == 0 ? Tuning.ScriptEveryMs : everyMs;
        Count = count == 0 ? (uint)languages.Length : count;
    }

    public uint EveryMs { get; }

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

    // Stands for the time since the user's last input: a step is the script's input, so the run keeps the active pace
    // while it changes layouts and idles a minute after the last change, as a real session would.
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
