using System.Runtime.InteropServices;
using LangBlink.Layouts;
using static Windows.Win32.PInvoke;

namespace LangBlink.Tests;

public class ActivityTests
{
    [Fact]
    public void PollsOftenWithInputAndRarelyAfterAPause()
    {
        var activity = new Activity();
        Assert.Equal(Tuning.ActivePollMs, activity.Period(0));
        Assert.Equal(Tuning.ActivePollMs, activity.Period(Tuning.IdleAfterMs - 1));
        Assert.False(activity.Idle);
        Assert.Equal(Tuning.IdlePollMs, activity.Period(Tuning.IdleAfterMs));
        Assert.True(activity.Idle);
    }

    [Fact]
    public void StopsWhileLockedOrWithTheDisplayOff()
    {
        var activity = new Activity { Locked = true };
        Assert.Equal(0u, activity.Period(0));
        activity.Locked = false;
        activity.DisplayOff = true;
        Assert.Equal(0u, activity.Period(0));
        activity.DisplayOff = false;
        Assert.Equal(Tuning.ActivePollMs, activity.Period(0));
    }

    [Fact]
    public void ReadsTheLockAndTheDisplayFromTheirMessages()
    {
        var activity = new Activity();
        Assert.True(activity.OnMessage(WM_WTSSESSION_CHANGE, WTS_SESSION_LOCK, 0));
        Assert.True(activity.Locked);
        Assert.False(activity.OnMessage(WM_WTSSESSION_CHANGE, WTS_SESSION_LOCK, 0));
        Assert.True(activity.OnMessage(WM_WTSSESSION_CHANGE, WTS_SESSION_UNLOCK, 0));
        Assert.False(activity.Locked);

        // POWERBROADCAST_SETTING: the setting's GUID, the length of the data, then the display state
        var setting = new byte[24];
        GUID_SESSION_DISPLAY_STATUS.TryWriteBytes(setting);
        BitConverter.TryWriteBytes(setting.AsSpan(16), 4u);
        nint memory = Marshal.AllocHGlobal(setting.Length);
        try
        {
            Marshal.Copy(setting, 0, memory, setting.Length);
            Assert.True(activity.OnMessage(WM_POWERBROADCAST, PBT_POWERSETTINGCHANGE, memory));
            Assert.True(activity.DisplayOff);
            // dimmed is on
            Marshal.WriteInt32(memory, 20, 2);
            Assert.True(activity.OnMessage(WM_POWERBROADCAST, PBT_POWERSETTINGCHANGE, memory));
            Assert.False(activity.DisplayOff);
        }
        finally
        {
            Marshal.FreeHGlobal(memory);
        }
    }
}
