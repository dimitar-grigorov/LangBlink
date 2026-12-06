using AppUpdate;
using LangBlink.Updates;
using Microsoft.Win32;

namespace LangBlink.Tests;

public class InstalledCopyTests
{
    const string Installed = @"C:\Apps\LangBlink\LangBlink.exe";

    [Theory]
    [InlineData(@"C:\Users\a\AppData\Local\Programs\LangBlink\", @"C:\Users\a\AppData\Local\Programs\LangBlink\LangBlink.exe", true)]
    [InlineData(@"c:\users\a\appdata\local\programs\langblink", @"C:\Users\a\AppData\Local\Programs\LangBlink\LangBlink.exe", true)]
    [InlineData(@"C:\Users\a\AppData\Local\Programs\LangBlink\", @"C:\Temp\LangBlink\LangBlink.exe", false)]
    [InlineData(@"C:\Users\a\AppData\Local\Programs\LangBlink\", @"C:\Users\a\AppData\Local\Programs\LangBlink\sub\LangBlink.exe", false)]
    [InlineData("", @"C:\LangBlink.exe", false)]
    public void OnlyTheInstalledCopyRecordsItsVersion(string installLocation, string exe, bool installed) =>
        Assert.Equal(installed, InstalledCopy.Matches(installLocation, exe));

    // A scratch key stands in for the uninstall entry, so the real one is never read or written.
    [Fact]
    public void ASelfUpdatedCopyWritesTheRunningVersionIntoTheUninstallEntry() => Assert.Equal("0.2.0", VersionAfterStart(Installed));

    [Fact]
    public void AnotherCopyLeavesTheUninstallEntryAlone() => Assert.Equal("0.1.0", VersionAfterStart(@"D:\Portable\LangBlink.exe"));

    [Fact]
    public void WithoutAnUninstallEntryNothingIsCreated()
    {
        using var scratch = new ScratchKey("InstalledCopy");
        InstalledCopy.Record(new AppVersion(0, 2, 0), Installed, scratch.Path);
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(scratch.Path);
        Assert.Null(key);
    }

    static string? VersionAfterStart(string exe)
    {
        using var scratch = new ScratchKey("InstalledCopy");
        using (RegistryKey entry = scratch.Open())
        {
            entry.SetValue("InstallLocation", @"C:\Apps\LangBlink\");
            entry.SetValue("DisplayVersion", "0.1.0");
        }
        InstalledCopy.Record(new AppVersion(0, 2, 0), exe, scratch.Path);
        return scratch.Value("DisplayVersion") as string;
    }
}
