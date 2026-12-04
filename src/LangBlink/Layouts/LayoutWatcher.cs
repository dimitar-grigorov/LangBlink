namespace LangBlink.Layouts;

// Decides from readings of the focused thread's layout when the layout changed. Pure: the readings come in, from
// LayoutReader, from ScriptedLayouts or from a test.
internal sealed class LayoutWatcher
{
    nint lastForeground, currentWindow, candidate;
    ulong foregroundSince;
    int candidateReadings;

    // From the first reading, whose layout must not be 0.
    public LayoutWatcher(nint foreground, nint hkl, ulong now)
    {
        Current = hkl;
        lastForeground = currentWindow = foreground;
        foregroundSince = now;
    }

    public nint Current { get; private set; }

    // The layout before the last change, and why it changed.
    public nint Previous { get; private set; }
    public ChangeReason Reason { get; private set; }

    // One reading taken at now; true when it completes a change.
    public bool Observe(nint foreground, nint hkl, ulong now)
    {
        if (foreground != lastForeground)
        {
            lastForeground = foreground;
            foregroundSince = now;
            candidateReadings = 0;
            return false;
        }
        // a newly focused thread can report a stale layout for a moment
        bool settled = now - foregroundSince >= Tuning.SettleAfterWindowChangeMs;
        if (hkl == 0 || hkl == Current)
        {
            candidateReadings = 0;
            // the window now showing the current layout, so that a change in it counts as the user's switch
            if (hkl == Current && settled)
                currentWindow = foreground;
            return false;
        }
        if (!settled)
            return false;

        if (hkl != candidate)
        {
            candidate = hkl;
            candidateReadings = 1;
        }
        else
        {
            candidateReadings++;
        }
        if (candidateReadings < Tuning.StableReadings)
            return false;

        Previous = Current;
        Current = hkl;
        Reason = foreground == currentWindow ? ChangeReason.Switched : ChangeReason.WindowChanged;
        currentWindow = foreground;
        candidateReadings = 0;
        return true;
    }
}
