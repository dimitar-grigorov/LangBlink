using System.Text;
using LangBlink.Layouts;
using LangBlink.Platform;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using static Windows.Win32.PInvoke;

namespace LangBlink.Settings;

// "Report a problem" and "Copy diagnostic info": the facts that help with a problem, put into a new GitHub issue in
// the user's browser or on the clipboard. The app itself sends nothing.
internal static unsafe class ProblemReport
{
    public const string ProjectPage = "https://github.com/dimitar-grigorov/LangBlink";

    // windows: major.minor.build.revision; layouts as Layout() writes them.
    public static string Text(string version, string windows, uint dpi, IReadOnlyList<string> layouts) =>
        $"{Strings.ReportVersion(version)}\n{Strings.ReportWindows(windows)}\n{Strings.ReportScale(dpi)}\n" +
        Strings.ReportLayouts(string.Join(", ", layouts));

    // EN-US 04090409: what the bubble shows, and the handle's low 32 bits, which name the layout variant.
    public static string Layout(string code, string country, nint hkl) =>
        $"{code}{(country.Length > 0 ? "-" + country : "")} {(uint)hkl:X8}";

    // The issue's title stays empty for the user; the body has room for the description above the facts.
    public static string IssueUrl(string info) =>
        $"{ProjectPage}/issues/new?title=&body={Escape($"{Strings.ReportPrompt}\n\n\n### {Strings.ReportHeading}\n\n```\n{info}\n```\n")}";

    // Percent-encoded UTF-8, everything but the unreserved characters of RFC 3986.
    public static string Escape(string text)
    {
        var escaped = new StringBuilder(text.Length * 3);
        foreach (byte b in Encoding.UTF8.GetBytes(text))
            if (b is >= (byte)'A' and <= (byte)'Z' or >= (byte)'a' and <= (byte)'z' or >= (byte)'0' and <= (byte)'9'
                or (byte)'-' or (byte)'.' or (byte)'_' or (byte)'~')
                escaped.Append((char)b);
            else
                escaped.Append('%').Append("0123456789ABCDEF"[b >> 4]).Append("0123456789ABCDEF"[b & 15]);
        return escaped.ToString();
    }

    // dpi: the settings window's monitor.
    public static string Collect(uint dpi)
    {
        int count = GetKeyboardLayoutList(0, null);
        var handles = new HKL[Math.Max(count, 0)];
        fixed (HKL* list = handles)
            count = GetKeyboardLayoutList(handles.Length, list);
        var layouts = new List<string>();
        for (int i = 0; i < count; i++)
        {
            InputLayout layout = LayoutNames.For((nint)handles[i].Value);
            layouts.Add(Layout(layout.Code, layout.Country, layout.Hkl));
        }
        return Text(BuildInfo.Version, WindowsVersion(), dpi, layouts);
    }

    // 10.0.26100.4652 with the update's revision; Environment.OSVersion would cost the exe 53 KB.
    static string WindowsVersion()
    {
        var version = new Registry(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", machine: true);
        version.TryRead("CurrentMajorVersionNumber", out uint major);
        version.TryRead("CurrentMinorVersionNumber", out uint minor);
        version.TryReadString("CurrentBuildNumber", out string build);
        return version.TryRead("UBR", out uint revision) ? $"{major}.{minor}.{build}.{revision}" : $"{major}.{minor}.{build}";
    }
}
