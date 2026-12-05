using LangBlink.Updates;

namespace LangBlink.Tests;

public class InstalledCopyTests
{
    [Theory]
    [InlineData(@"C:\Users\a\AppData\Local\Programs\LangBlink\", @"C:\Users\a\AppData\Local\Programs\LangBlink\LangBlink.exe", true)]
    [InlineData(@"c:\users\a\appdata\local\programs\langblink", @"C:\Users\a\AppData\Local\Programs\LangBlink\LangBlink.exe", true)]
    [InlineData(@"C:\Users\a\AppData\Local\Programs\LangBlink\", @"C:\Temp\LangBlink\LangBlink.exe", false)]
    [InlineData(@"C:\Users\a\AppData\Local\Programs\LangBlink\", @"C:\Users\a\AppData\Local\Programs\LangBlink\sub\LangBlink.exe", false)]
    [InlineData("", @"C:\LangBlink.exe", false)]
    public void OnlyTheInstalledCopyRecordsItsVersion(string installLocation, string exe, bool installed) =>
        Assert.Equal(installed, InstalledCopy.Matches(installLocation, exe));
}
