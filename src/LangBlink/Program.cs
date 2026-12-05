using System.Runtime.InteropServices;
using LangBlink.Platform;
using Windows.Win32.System.LibraryLoader;
using Windows.Win32.System.Memory;
using Windows.Win32.System.SystemServices;
using Windows.Win32.System.Threading;
using Windows.Win32.UI.WindowsAndMessaging;
using static Windows.Win32.PInvoke;

// The P/Invoke half of loading DLLs from System32 only; Harden does it for everything else.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace LangBlink;

internal static unsafe class Program
{
    static int Main(string[] args)
    {
        Harden();
        CommandLine cmd = CommandLine.Parse(args);
        if (cmd.Action == CommandAction.Help || cmd.Error is not null)
        {
            MessageBox(default, cmd.Error is null ? Strings.Usage : Strings.UnknownArgument(cmd.Error), Strings.Title,
                cmd.Error is null ? MESSAGEBOX_STYLE.MB_ICONINFORMATION : MESSAGEBOX_STYLE.MB_ICONWARNING);
            return cmd.Error is null ? 0 : 1;
        }
        string appName = Paths.AppName(cmd.Profile);
        Log.App = appName;
        if (cmd.Log)
            Log.Enable(cmd.LogPath ?? Paths.DefaultLogFile(appName));

        var instance = new Instance(appName);
        if (cmd.Action == CommandAction.Exit)
            return instance.Signal(InstanceCommand.Exit, wait: true) ? 0 : 1;
        // after an update the old process is still closing: the second-start path would find nothing to ask
        if (!instance.Claim(cmd.Restarted ? Tuning.RestartWaitMs : 0))
        {
            if (cmd.Restarted)
                Log.Line($"restarted, but another instance still runs after {Tuning.RestartWaitMs} ms");
            // a start at sign-in that finds LangBlink already started by the user opens no window
            if (!cmd.Autostart && !cmd.Restarted)
                instance.Signal(InstanceCommand.OpenSettings, wait: false);
            return 0;
        }
        return new App(appName).Run(cmd);
    }

    // DLLs load from System32 only, so a planted copy beside the exe, as in a Downloads folder, is never picked up;
    // a corrupted heap ends the process rather than letting it run on.
    static void Harden()
    {
        SetDefaultDllDirectories(LOAD_LIBRARY_FLAGS.LOAD_LIBRARY_SEARCH_SYSTEM32);
        HeapSetInformation(default, HEAP_INFORMATION_CLASS.HeapEnableTerminationOnCorruption, null, 0);
        var images = new PROCESS_MITIGATION_IMAGE_LOAD_POLICY
        {
            NoRemoteImages = true,
            NoLowMandatoryLabelImages = true,
            PreferSystem32Images = true,
        };
        SetProcessMitigationPolicy(PROCESS_MITIGATION_POLICY.ProcessImageLoadPolicy, &images,
            (nuint)sizeof(PROCESS_MITIGATION_IMAGE_LOAD_POLICY));
    }
}
