using LangBlink.Layouts;

namespace LangBlink.Tests;

public class ScriptedLayoutsTests
{
    const ushort Bulgarian = 0x0402, English = 0x0409, German = 0x0407;
    static readonly nint BG = ScriptedLayouts.LayoutOf(Bulgarian), EN = ScriptedLayouts.LayoutOf(English),
        DE = ScriptedLayouts.LayoutOf(German);

    [Fact]
    public void ALanguageGetsItsOwnLayout() => Assert.Equal(0x04020402, BG);

    [Fact]
    public void StartsAtTheLastLanguageAndChangesToTheFirst()
    {
        var script = new ScriptedLayouts([Bulgarian, English, German], 300, 4);
        Assert.Equal(DE, script.Read(1000, out _));
        Assert.Equal(DE, script.Read(1299, out _));
        Assert.Equal(BG, script.Read(1300, out _));
        Assert.Equal(EN, script.Read(1600, out _));
        Assert.Equal(DE, script.Read(1900, out _));
        Assert.Equal(BG, script.Read(2200, out _));
        // after the last change the readings stay
        Assert.Equal(BG, script.Read(60_000, out _));
    }

    // Roadmap step 3's Verify: --simulate bg-BG,en-US --every 300 --count 20 gives 20 switches, BG first.
    [Fact]
    public void TheWatcherSeesEachStepAsOneSwitch()
    {
        var script = new ScriptedLayouts([Bulgarian, English], 300, 20);
        ulong now = 5000;
        nint start = script.Read(now, out nint window);
        var watcher = new LayoutWatcher(window, start, now);
        var changes = new List<nint>();
        // the poll timer is coalescable: a quarter period early or late
        for (int i = 0; now < 5000 + 20 * 300 + 5000; i++)
        {
            now += i % 2 == 0 ? Tuning.ActivePollMs * 3 / 4 : Tuning.ActivePollMs * 5 / 4;
            nint hkl = script.Read(now, out nint foreground);
            if (!watcher.Observe(foreground, hkl, now))
                continue;
            Assert.Equal(ChangeReason.Switched, watcher.Reason);
            changes.Add(watcher.Current);
        }
        Assert.Equal(20, changes.Count);
        for (int i = 0; i < changes.Count; i++)
            Assert.Equal(i % 2 == 0 ? BG : EN, changes[i]);
    }

    [Fact]
    public void AStepStandsForInput()
    {
        var script = new ScriptedLayouts([Bulgarian, English], 300, 2);
        script.Read(1000, out _);
        Assert.Equal(250u, script.IdleMs(1250));
        Assert.Equal(50u, script.IdleMs(1350));
        Assert.Equal(0u, script.IdleMs(1600));
        // the last change was at 1600
        Assert.Equal(61_000u, script.IdleMs(62_600));
    }

    [Fact]
    public void DefaultsToOneChangePerLanguageAtTheDefaultPace()
    {
        var script = new ScriptedLayouts([Bulgarian, English, German], 0, 0);
        Assert.Equal(3u, script.Count);
        Assert.Equal(Tuning.ScriptEveryMs, script.EveryMs);
    }
}
