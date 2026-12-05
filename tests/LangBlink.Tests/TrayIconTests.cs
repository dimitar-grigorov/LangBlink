using LangBlink.Layouts;
using LangBlink.Tray;
using Windows.Win32;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace LangBlink.Tests;

// The tray icon against a taskbar in memory: what it sends, and what it does when Explorer refuses.
public class TrayIconTests
{
    sealed class Taskbar
    {
        public readonly List<(NOTIFY_ICON_MESSAGE Message, NOTIFYICONDATAW Data)> Calls = [];
        // Explorer's answer to each message
        public Func<NOTIFY_ICON_MESSAGE, bool> Answer = _ => true;

        public bool Call(NOTIFY_ICON_MESSAGE message, in NOTIFYICONDATAW data)
        {
            Calls.Add((message, data));
            return Answer(message);
        }

        public NOTIFY_ICON_MESSAGE[] Messages() => [.. Calls.Select(c => c.Message)];

        public string[] Notices() => [.. Calls.Where(c => (c.Data.uFlags & NOTIFY_ICON_DATA_FLAGS.NIF_INFO) != 0)
            .Select(c => c.Data.szInfoTitle.ToString())];
    }

    static TrayIcon Icon(Taskbar taskbar) => new(default, 0x8001, taskbar.Call);

    static readonly InputLayout Bulgarian = new(0x04020402, "BG", "BG", "bg-BG", "Bulgarian (Bulgaria)", "Bulgarian"),
        English = new(0x04090409, "EN", "US", "en-US", "English (United States)", "US");

    static readonly TrayLook Code = new(TrayKind.Code, "BG", "", 0x1E1E1E, 0xFFFFFF, ["EN"]),
        Flag = new(TrayKind.Flag, "", "BG", 0x1E1E1E, 0xFFFFFF, []);

    [Fact]
    public void ANewLookReplacesTheIconAndTheOldOneIsDestroyed()
    {
        var taskbar = new Taskbar();
        TrayIcon tray = Icon(taskbar);
        tray.Add();
        Assert.True(tray.Update(Bulgarian, Code));
        HICON code = tray.Icon;
        Assert.False(code.IsNull);
        Assert.Equal(code, taskbar.Calls.Last().Data.hIcon);
        // the same look again keeps the icon
        tray.Update(Bulgarian, new TrayLook(TrayKind.Code, "BG", "", 0x1E1E1E, 0xFFFFFF, ["EN"]));
        Assert.Equal(code, tray.Icon);
        tray.Update(Bulgarian, Flag);
        Assert.NotEqual(code, tray.Icon);
        Assert.Equal(tray.Icon, taskbar.Calls.Last().Data.hIcon);
        // destroyed already, so a second destroy fails
        Assert.False(PInvoke.DestroyIcon(code));
        tray.Remove();
    }

    [Fact]
    public void ALookSetWhileHiddenIsDrawnWhenTheIconComesBack()
    {
        var taskbar = new Taskbar();
        TrayIcon tray = Icon(taskbar);
        tray.Hidden = true;
        Assert.True(tray.Update(Bulgarian, Flag));
        Assert.True(tray.Icon.IsNull);
        tray.Hidden = false;
        Assert.True(tray.Add());
        HICON flag = tray.Icon;
        Assert.False(flag.IsNull);
        Assert.Equal(flag, taskbar.Calls.Last(c => c.Message == NOTIFY_ICON_MESSAGE.NIM_ADD).Data.hIcon);
        tray.Remove();
        Assert.False(PInvoke.DestroyIcon(flag));
    }

    [Fact]
    public void AnAddedIconTakesTheVersion4Messages()
    {
        var taskbar = new Taskbar();
        TrayIcon tray = Icon(taskbar);
        Assert.True(tray.Missing);
        Assert.True(tray.Add());
        Assert.Equal([NOTIFY_ICON_MESSAGE.NIM_ADD, NOTIFY_ICON_MESSAGE.NIM_SETVERSION], taskbar.Messages());
        Assert.Equal(PInvoke.NOTIFYICON_VERSION_4, taskbar.Calls[1].Data.Anonymous.uVersion);
        Assert.True(tray.Added);
        Assert.False(tray.Missing);
    }

    [Fact]
    public void ARefusedAddIsTriedAsAModifySinceATimedOutAddMayHaveLanded()
    {
        var taskbar = new Taskbar { Answer = m => m != NOTIFY_ICON_MESSAGE.NIM_ADD };
        TrayIcon tray = Icon(taskbar);
        Assert.True(tray.Add());
        Assert.Equal([NOTIFY_ICON_MESSAGE.NIM_ADD, NOTIFY_ICON_MESSAGE.NIM_MODIFY, NOTIFY_ICON_MESSAGE.NIM_SETVERSION],
            taskbar.Messages());
    }

    [Fact]
    public void WithoutATaskbarTheIconIsMissingUntilALaterAdd()
    {
        var taskbar = new Taskbar { Answer = _ => false };
        TrayIcon tray = Icon(taskbar);
        Assert.False(tray.Add());
        Assert.True(tray.Missing);
        Assert.False(tray.Update(Bulgarian, TrayLook.App));
        taskbar.Answer = _ => true;
        Assert.True(tray.Add());
        Assert.False(tray.Missing);
        // the add carries the tooltip set while the icon was missing
        Assert.Equal(Strings.Tooltip("BG", "Bulgarian (Bulgaria)", "Bulgarian"),
            taskbar.Calls.Last(c => c.Message == NOTIFY_ICON_MESSAGE.NIM_ADD).Data.szTip.ToString());
    }

    [Fact]
    public void AnIconExplorerLostShowsInTheUpdate()
    {
        var taskbar = new Taskbar();
        TrayIcon tray = Icon(taskbar);
        tray.Add();
        Assert.True(tray.Update(Bulgarian, TrayLook.App));
        taskbar.Answer = _ => false;
        Assert.False(tray.Update(English, TrayLook.App));
    }

    // Shell_NotifyIcon waits for Explorer, which can hang for seconds
    [Fact]
    public void AnUnchangedLookAndTooltipSendNothing()
    {
        var taskbar = new Taskbar();
        TrayIcon tray = Icon(taskbar);
        tray.Add();
        tray.Update(Bulgarian, Code);
        int calls = taskbar.Calls.Count;
        Assert.True(tray.Update(Bulgarian, new TrayLook(TrayKind.Code, "BG", "", 0x1E1E1E, 0xFFFFFF, ["EN"])));
        Assert.Equal(calls, taskbar.Calls.Count);
        // another tooltip with the same icon, or another look, is sent
        tray.Update(new InputLayout(0x04020402, "BG", "BG", "bg-BG", "Bulgarian (Bulgaria)", "Bulgarian (Phonetic)"), Code);
        Assert.Equal(calls + 1, taskbar.Calls.Count);
        tray.Update(Bulgarian, Flag);
        Assert.Equal(calls + 2, taskbar.Calls.Count);
        tray.Remove();
    }

    [Fact]
    public void AHiddenIconIsRemovedAndNeverAddedNorMissing()
    {
        var taskbar = new Taskbar();
        TrayIcon tray = Icon(taskbar);
        tray.Add();
        taskbar.Calls.Clear();
        tray.Hidden = true;
        Assert.Equal([NOTIFY_ICON_MESSAGE.NIM_DELETE], taskbar.Messages());
        Assert.False(tray.Added);
        Assert.False(tray.Missing);
        Assert.True(tray.Add());
        Assert.True(tray.Update(Bulgarian, TrayLook.App));
        Assert.Single(taskbar.Calls);
        tray.Hidden = false;
        Assert.True(tray.Missing);
        Assert.True(tray.Add());
        Assert.False(tray.Missing);
    }

    [Fact]
    public void ANoticeWaitsForTheIconAndIsShownOnce()
    {
        var taskbar = new Taskbar();
        TrayIcon tray = Icon(taskbar);
        Assert.False(tray.Notify("Updated", "LangBlink was updated"));
        Assert.Empty(taskbar.Calls);
        tray.Add();
        Assert.Equal(["Updated"], taskbar.Notices());
        tray.Add();
        Assert.Single(taskbar.Notices());
    }

    [Fact]
    public void ANoticeTheTaskbarRefusedWaitsForTheNextAdd()
    {
        var taskbar = new Taskbar();
        TrayIcon tray = Icon(taskbar);
        tray.Add();
        taskbar.Answer = m => m != NOTIFY_ICON_MESSAGE.NIM_MODIFY;
        Assert.False(tray.Notify("Updated", "text"));
        taskbar.Answer = _ => true;
        tray.Add();
        Assert.Equal(["Updated", "Updated"], taskbar.Notices());
        tray.Add();
        Assert.Equal(2, taskbar.Notices().Length);
    }

    [Fact]
    public void ANoticeWhileHiddenWaitsForTheIcon()
    {
        var taskbar = new Taskbar();
        TrayIcon tray = Icon(taskbar);
        tray.Hidden = true;
        Assert.False(tray.Notify("Updated", "text"));
        Assert.Empty(taskbar.Notices());
        tray.Hidden = false;
        tray.Add();
        Assert.Equal(["Updated"], taskbar.Notices());
    }

    [Fact]
    public void ANoticesTextsAreCutToWhatTheStructureHolds()
    {
        var taskbar = new Taskbar();
        TrayIcon tray = Icon(taskbar);
        tray.Add();
        tray.Notify(new string('t', 100), new string('x', 400));
        NOTIFYICONDATAW data = taskbar.Calls.Last().Data;
        Assert.Equal(63, data.szInfoTitle.ToString().Length);
        Assert.Equal(255, data.szInfo.ToString().Length);
        Assert.True((data.dwInfoFlags & NOTIFY_ICON_INFOTIP_FLAGS.NIIF_RESPECT_QUIET_TIME) != 0);
    }
}
