using LangBlink.Platform;
using Microsoft.Win32;

namespace LangBlink.Tests;

// On a scratch key in place of Themes\Personalize.
public sealed class WindowsThemeTests : IDisposable
{
    readonly ScratchKey scratch = new("WindowsTheme");

    public void Dispose() => scratch.Dispose();

    bool Light() => WindowsTheme.AppsLight(new Platform.Registry(scratch.Path));

    void Set(object value, RegistryValueKind kind)
    {
        using RegistryKey key = scratch.Open();
        key.SetValue("AppsUseLightTheme", value, kind);
    }

    [Fact]
    public void LightWhenWindowsHasNoValue() => Assert.True(Light());

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void TheValueTellsTheMode(int value, bool light)
    {
        Set(value, RegistryValueKind.DWord);
        Assert.Equal(light, Light());
    }

    [Fact]
    public void LightWhenTheValueIsNotANumber()
    {
        Set("0", RegistryValueKind.String);
        Assert.True(Light());
    }

    // the taskbar's mode is dark without the value, as before Windows 10 1903
    [Theory]
    [InlineData(null, false)]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void TheTaskbarsModeHasItsOwnValue(int? value, bool light)
    {
        if (value is int set)
        {
            using RegistryKey key = scratch.Open();
            key.SetValue("SystemUsesLightTheme", set, RegistryValueKind.DWord);
        }
        Set(1, RegistryValueKind.DWord);
        Assert.Equal(light, WindowsTheme.TaskbarLight(new Platform.Registry(scratch.Path)));
    }

    [Theory]
    [InlineData(0x123456u, 0x563412u)]
    [InlineData(0xFF0000u, 0x0000FFu)]
    public void AColorRefHasRedInTheLowByteEitherWay(uint rgb, uint colorRef)
    {
        Assert.Equal(colorRef, WindowsTheme.SwapRedBlue(rgb));
        Assert.Equal(rgb, WindowsTheme.SwapRedBlue(colorRef));
    }
}
