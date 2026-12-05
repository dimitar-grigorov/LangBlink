using System.Text;
using LangBlink.Layouts;
using LangBlink.Platform;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using static Windows.Win32.PInvoke;

namespace LangBlink.Settings;

// The facts that help with a problem, each as the issue form's field takes it.
internal sealed class ProblemInfo(string version, string windows, string scale, string layouts)
{
    // "LangBlink 0.3.1"
    public string Version => version;
    // "Windows 10.0.26100.4652"
    public string Windows => windows;
    // "175 % (168 dpi)"
    public string Scale => scale;
    // "EN-US 04090409, BG-BG F0030402"
    public string Layouts => layouts;

    // What "Copy diagnostic info" puts on the clipboard, a line each.
    public string Text => $"{version}\n{windows}\n{Strings.ReportScaleLine(scale)}\n{Strings.ReportLayouts(layouts)}";
}

// "Report a problem" and "Copy diagnostic info": the facts that help with a problem, put into a new GitHub issue in
// the user's browser or on the clipboard. The app itself sends nothing.
internal static unsafe class ProblemReport
{
    public const string ProjectPage = $"https://github.com/{BuildInfo.GitHubOwner}/{BuildInfo.GitHubRepo}";

    // windows: major.minor.build.revision; layouts as Layout() writes them.
    public static ProblemInfo Info(string version, string windows, uint dpi, IReadOnlyList<string> layouts) =>
        new(Strings.ReportVersion(version), Strings.ReportWindows(windows), Strings.ReportScale(dpi),
            string.Join(", ", layouts));

    // EN-US 04090409: what the bubble shows, and the handle's low 32 bits, which name the layout variant.
    public static string Layout(string code, string country, nint hkl) =>
        $"{code}{(country.Length > 0 ? "-" + country : "")} {(uint)hkl:X8}";

    // The issue form .github/ISSUE_TEMPLATE/bug.yml with the facts in its fields, named by their ids; the user writes
    // the rest.
    public static string IssueUrl(ProblemInfo info) =>
        $"{ProjectPage}/issues/new?template=bug.yml&version={Escape(info.Version)}&windows={Escape(info.Windows)}" +
        $"&scale={Escape(info.Scale)}&layouts={Escape(info.Layouts)}";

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
    public static ProblemInfo Collect(uint dpi)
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
        return Info(BuildInfo.Version, WindowsVersion(), dpi, layouts);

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
