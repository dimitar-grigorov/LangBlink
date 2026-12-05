using LangBlink.Layouts;
using LangBlink.Tray;
using Windows.Win32;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;
using static LangBlink.Tests.TestLayouts;

namespace LangBlink.Tests;

// The tray icon against a taskbar in memory: what it sends, and what it does when Explorer refuses.
public sealed class TrayIconTests : IDisposable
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

    const uint CallbackMessage = PInvoke.WM_APP + 1;
    readonly Taskbar taskbar = new();
    readonly TrayIcon tray;

    public TrayIconTests() => tray = new(default, CallbackMessage, taskbar.Call);

    public void Dispose() => tray.Remove();

    static readonly TrayLook Code = new(TrayKind.Code, "BG", "", 0x1E1E1E, 0xFFFFFF, ["EN"]),
        Flag = new(TrayKind.Flag, "", "BG", 0x1E1E1E, 0xFFFFFF, []);

    [Fact]
    public void ANewLookReplacesTheIconAndTheOldOneIsDestroyed()
    {
        Assert.True(tray.Add());
        Assert.True(tray.Update(Bulgarian, Code));
        HICON code = tray.Icon;
        Assert.False(code.IsNull);
        Assert.Equal(code, taskbar.Calls.Last().Data.hIcon);
        Assert.True(tray.Update(Bulgarian, Flag));
        Assert.NotEqual(code, tray.Icon);
        Assert.Equal(tray.Icon, taskbar.Calls.Last().Data.hIcon);
        // destroyed already, so a second destroy fails
        Assert.False(PInvoke.DestroyIcon(code));
    }

    [Fact]
    public void ALookSetWhileHiddenIsDrawnWhenTheIconComesBack()
    {
        tray.Hidden = true;
        Assert.True(tray.Update(Bulgarian, Flag));
        Assert.True(tray.Icon.IsNull);
        tray.Hidden = false;
        Assert.True(tray.Add());
        HICON flag = tray.Icon;
        Assert.False(flag.IsNull);
        NOTIFYICONDATAW added = Assert.Single(taskbar.Calls, c => c.Message == NOTIFY_ICON_MESSAGE.NIM_ADD).Data;
        Assert.Equal(flag, added.hIcon);
        Assert.Equal(Strings.Tooltip(Bulgarian.Code, Bulgarian.LanguageName, Bulgarian.LayoutName), added.szTip.ToString());

        taskbar.Calls.Clear();
        Assert.True(tray.Update(Bulgarian, Flag));
        Assert.Empty(taskbar.Calls);
        Assert.Equal(flag, tray.Icon);
    }

    [Fact]
    public void AnAddedIconTakesTheVersion4Messages()
    {
        Assert.True(tray.Missing);
        Assert.True(tray.Add());
        Assert.Equal([NOTIFY_ICON_MESSAGE.NIM_ADD, NOTIFY_ICON_MESSAGE.NIM_SETVERSION], taskbar.Messages());
        Assert.Equal(PInvoke.NOTIFYICON_VERSION_4, taskbar.Calls[1].Data.Anonymous.uVersion);
        Assert.Equal(CallbackMessage, taskbar.Calls[0].Data.uCallbackMessage);
        Assert.True(tray.Added);
        Assert.False(tray.Missing);
    }

    [Fact]
    public void ARefusedAddIsTriedAsAModifySinceATimedOutAddMayHaveLanded()
    {
        taskbar.Answer = m => m != NOTIFY_ICON_MESSAGE.NIM_ADD;
        Assert.True(tray.Add());
        Assert.Equal([NOTIFY_ICON_MESSAGE.NIM_ADD, NOTIFY_ICON_MESSAGE.NIM_MODIFY, NOTIFY_ICON_MESSAGE.NIM_SETVERSION],
            taskbar.Messages());
    }

    [Fact]
    public void WithoutATaskbarTheIconIsMissingUntilALaterAdd()
    {
        taskbar.Answer = _ => false;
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
    public void AnUpdateRefusedByExplorerCanBeRecoveredWithTheLatestTooltip()
    {
        Assert.True(tray.Add());
        Assert.True(tray.Update(Bulgarian, TrayLook.App));
        taskbar.Answer = _ => false;
        Assert.False(tray.Update(English, TrayLook.App));
        taskbar.Answer = _ => true;
        Assert.True(tray.Add());
        Assert.Equal(Strings.Tooltip(English.Code, English.LanguageName, English.LayoutName),
            taskbar.Calls.Last(c => c.Message == NOTIFY_ICON_MESSAGE.NIM_ADD).Data.szTip.ToString());
    }

    // Avoid a synchronous Explorer call when the icon and tooltip already match.
    [Fact]
    public void AnUnchangedLookAndTooltipSendNothing()
    {
        Assert.True(tray.Add());
        Assert.True(tray.Update(Bulgarian, Code));
        int calls = taskbar.Calls.Count;
        Assert.True(tray.Update(Bulgarian, new TrayLook(TrayKind.Code, "BG", "", 0x1E1E1E, 0xFFFFFF, ["EN"])));
        Assert.Equal(calls, taskbar.Calls.Count);
        // another tooltip with the same icon, or another look, is sent
        var phonetic = new InputLayout(Bulgarian.Hkl, Bulgarian.Code, Bulgarian.Country, Bulgarian.Tag,
            Bulgarian.LanguageName, "Bulgarian (Phonetic)");
        Assert.True(tray.Update(phonetic, Code));
        Assert.Equal(calls + 1, taskbar.Calls.Count);
        Assert.Equal(Strings.Tooltip(phonetic.Code, phonetic.LanguageName, phonetic.LayoutName),
            taskbar.Calls[^1].Data.szTip.ToString());
        Assert.True(tray.Update(Bulgarian, Flag));
        Assert.Equal(calls + 2, taskbar.Calls.Count);
    }

    [Fact]
    public void AHiddenIconIsRemovedAndNeverAddedNorMissing()
    {
        Assert.True(tray.Add());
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ANoticeWaitsForAVisibleIconAndIsDeliveredOnce(bool hidden)
    {
        tray.Hidden = hidden;
        Assert.False(tray.Notify("Updated", "LangBlink was updated"));
        Assert.Empty(taskbar.Notices());
        if (hidden)
        {
            Assert.True(tray.Add());
            Assert.Empty(taskbar.Notices());
            tray.Hidden = false;
        }

        Assert.True(tray.Add());
        Assert.Equal(["Updated"], taskbar.Notices());
        Assert.True(tray.Add());
        Assert.Single(taskbar.Notices());
    }

    [Fact]
    public void ANoticeTheTaskbarRefusedWaitsForTheNextAdd()
    {
        Assert.True(tray.Add());
        taskbar.Answer = m => m != NOTIFY_ICON_MESSAGE.NIM_MODIFY;
        Assert.False(tray.Notify("Updated", "text"));
        taskbar.Answer = _ => true;
        Assert.True(tray.Add());
        Assert.Equal(["Updated", "Updated"], taskbar.Notices());
        Assert.True(tray.Add());
        Assert.Equal(2, taskbar.Notices().Length);
    }

    [Fact]
    public void ANoticesTextsAreCutToWhatTheStructureHolds()
    {
        Assert.True(tray.Add());
        Assert.True(tray.Notify(new string('t', 100), new string('x', 400)));
        NOTIFYICONDATAW data = taskbar.Calls.Last().Data;
        Assert.Equal(63, data.szInfoTitle.ToString().Length);
        Assert.Equal(255, data.szInfo.ToString().Length);
        Assert.True((data.dwInfoFlags & NOTIFY_ICON_INFOTIP_FLAGS.NIIF_RESPECT_QUIET_TIME) != 0);
    }
}
