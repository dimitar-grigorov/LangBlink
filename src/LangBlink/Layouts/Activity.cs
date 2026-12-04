using System.Runtime.InteropServices;
using LangBlink.Platform;
using Windows.Win32.Foundation;
using Windows.Win32.System.Power;
using Windows.Win32.System.RemoteDesktop;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;
using static Windows.Win32.PInvoke;

namespace LangBlink.Layouts;

// How often to read the layout: often while the user gives input, rarely after a pause, never while the session is
// locked or the display is off.
internal sealed unsafe class Activity
{
    HPOWERNOTIFY displayNotification;

    public bool Locked { get; set; }
    public bool DisplayOff { get; set; }

    // False until Windows sends the window the lock and unlock; right after sign-in that can take App's retries.
    public bool LockMessages { get; private set; }

    // No input for Tuning.IdleAfterMs: the timer only reads the time of the last input, no layout.
    public bool Idle { get; private set; }

    // The poll period after idleMs without input; 0 stops the timer.
    public uint Period(uint idleMs)
    {
        Idle = idleMs >= Tuning.IdleAfterMs;
        return Locked || DisplayOff ? 0 : Idle ? Tuning.IdlePollMs : Tuning.ActivePollMs;
    }

    public string Describe() =>
        Locked ? "stopped (locked)" : DisplayOff ? "stopped (display off)" : Idle ? "idle" : "active";

    // The time since the session's last input. It reads only that time: no keys, no hook.
    public static uint InputIdleMs()
    {
        var info = new LASTINPUTINFO { cbSize = (uint)sizeof(LASTINPUTINFO) };
        return GetLastInputInfo(ref info) ? GetTickCount() - info.dwTime : 0;
    }

    // Has Windows tell the window about the lock and the display; the first display message brings its state. The
    // display is the session's: Microsoft names that one for applications, the console's for kernel-mode code.
    public void Start(HWND window)
    {
        if (!ListenForLock(window))
            Log.Line($"no session lock messages, error {Marshal.GetLastPInvokeError()}");
        displayNotification = RegisterPowerSettingNotification((HANDLE)window.Value, GUID_SESSION_DISPLAY_STATUS,
            REGISTER_NOTIFICATION_FLAGS.DEVICE_NOTIFY_WINDOW_HANDLE);
        if (displayNotification.IsNull)
            Log.Line($"no display state messages, error {Marshal.GetLastPInvokeError()}");
    }

    // Asks for the lock messages, then reads the lock state. False, with the last error of
    // WTSRegisterSessionNotification, while it fails: RPC_S_INVALID_BINDING until Remote Desktop Services are up.
    public bool ListenForLock(HWND window)
    {
        LockMessages = WTSRegisterSessionNotification(window, NOTIFY_FOR_THIS_SESSION);
        if (LockMessages)
            Locked = SessionLocked();
        return LockMessages;
    }

    public void Stop(HWND window)
    {
        if (LockMessages)
            WTSUnRegisterSessionNotification(window);
        LockMessages = false;
        if (!displayNotification.IsNull)
            UnregisterPowerSettingNotification(displayNotification);
        displayNotification = default;
    }

    // A message to the window that Start registered; true when it changed the lock or the display state.
    public bool OnMessage(uint msg, nuint wp, nint lp)
    {
        bool locked = Locked, displayOff = DisplayOff;
        if (msg == WM_WTSSESSION_CHANGE && wp is WTS_SESSION_LOCK or WTS_SESSION_UNLOCK)
        {
            Locked = wp == WTS_SESSION_LOCK;
        }
        else if (msg == WM_POWERBROADCAST && wp == PBT_POWERSETTINGCHANGE)
        {
            var setting = (POWERBROADCAST_SETTING*)lp;
            // the display state is 0 off, 1 on, 2 dimmed
            if (setting->PowerSetting == GUID_SESSION_DISPLAY_STATUS && setting->DataLength >= sizeof(uint))
                DisplayOff = *(uint*)&setting->Data == 0;
        }
        return Locked != locked || DisplayOff != displayOff;
    }

    // A start while the session is locked, as a restart by an update, gets no lock message until the next unlock.
    static bool SessionLocked()
    {
        if (!WTSQuerySessionInformation(default, WTS_CURRENT_SESSION, WTS_INFO_CLASS.WTSSessionInfoEx, out PWSTR data,
                out uint size))
            return false;
        var info = (WTSINFOEXW*)data.Value;
        bool locked = size >= sizeof(WTSINFOEXW) && info->Level == 1
            && info->Data.WTSInfoExLevel1.SessionFlags == WTS_SESSIONSTATE_LOCK;
        WTSFreeMemory(data.Value);
        return locked;
    }
}
