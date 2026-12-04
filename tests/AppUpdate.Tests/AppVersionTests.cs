namespace AppUpdate.Tests;

// Ported from the predecessor's tests/updater_test.cpp, which read the version from a GitHub tag and so skipped a leading 'v'
// and a suffix. The manifest carries the bare version: both are refused now.
public class AppVersionTests
{
    [Theory]
    [InlineData("0.1.0", 0, 1, 0)]
    [InlineData("1.2.3", 1, 2, 3)]
    [InlineData("10.0.25", 10, 0, 25)]
    [InlineData("2147483647.0.0", int.MaxValue, 0, 0)]
    public void ReadsMajorMinorPatch(string text, int major, int minor, int patch)
    {
        Assert.True(AppVersion.TryParse(text, out AppVersion version));
        Assert.Equal(new AppVersion(major, minor, patch), version);
        Assert.Equal(text, version.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("latest")]
    [InlineData("1.2")]
    [InlineData("1.2.")]
    [InlineData("1..3")]
    [InlineData("1.2.3.4")]
    [InlineData("v1.2.3")]
    [InlineData("1.2.3-rc1")]
    [InlineData("01.2.3")]
    [InlineData(" 1.2.3")]
    [InlineData("1.2.3 ")]
    [InlineData("-1.2.3")]
    [InlineData("+1.2.3")]
    [InlineData("1.2.x")]
    [InlineData("2147483648.0.0")]
    [InlineData("\x0661.2.3")]
    public void RefusesAnythingElse(string text)
    {
        Assert.False(AppVersion.TryParse(text, out AppVersion version));
        Assert.Equal(default(AppVersion), version);
        Assert.Throws<FormatException>(() => AppVersion.Parse(text));
    }

    [Fact]
    public void ComparesNumbersNotText()
    {
        Assert.True(AppVersion.Parse("1.10.0") > AppVersion.Parse("1.9.9"));
        Assert.True(AppVersion.Parse("2.0.0") > AppVersion.Parse("1.99.99"));
        Assert.True(AppVersion.Parse("0.1.9") < AppVersion.Parse("0.1.10"));
        Assert.False(AppVersion.Parse("1.10.0") > AppVersion.Parse("1.10.0"));
        Assert.True(AppVersion.Parse("1.10.0") <= AppVersion.Parse("1.10.0"));
        Assert.Equal(new AppVersion(1, 10, 0), AppVersion.Parse("1.10.0"));
        Assert.NotEqual(new AppVersion(1, 1, 0), AppVersion.Parse("1.10.0"));
    }

    [Fact]
    public void HasNoNegativeParts() => Assert.Throws<ArgumentOutOfRangeException>(() => new AppVersion(1, -1, 0));
}
