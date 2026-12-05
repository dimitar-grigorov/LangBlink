using LangBlink.Layouts;

namespace LangBlink.Tests;

internal static class TestLayouts
{
    public static readonly InputLayout Bulgarian =
        new(0x04020402, "BG", "BG", "bg-BG", "Bulgarian (Bulgaria)", "Bulgarian");

    public static readonly InputLayout English =
        new(0x04090409, "EN", "US", "en-US", "English (United States)", "US");
}
