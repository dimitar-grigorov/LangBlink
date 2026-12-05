using LangBlink.Layouts;

namespace LangBlink.Tests;

// They read Windows' locale data and its Keyboard Layouts key, the same on every installation.
public class LayoutNamesTests
{
    // As Windows hands a layout out on x64: sign-extended, so a variant's is 0xFFFFFFFFF0AF0402.
    static nint Hkl(uint value) => (int)value;

    [Theory]
    [InlineData(0x04090409u, "EN", "US")]
    // the UK layout for US English is still English
    [InlineData(0x08090409u, "EN", "US")]
    // a variant layout, Bulgarian (Phonetic Traditional)
    [InlineData(0xF0AF0402u, "BG", "BG")]
    [InlineData(0x04110411u, "JA", "JP")]
    // Hawaiian has only a three-letter code
    [InlineData(0x04750475u, "HAW", "US")]
    [InlineData(0x08090809u, "EN", "GB")]
    public void CodeAndCountryComeFromTheLanguage(uint hkl, string code, string country)
    {
        InputLayout layout = LayoutNames.Read(Hkl(hkl));
        Assert.Equal(code, layout.Code);
        Assert.Equal(country, layout.Country);
    }

    // a variant layout keeps its language's tag
    [Theory]
    [InlineData(0x04020402u, "bg-BG")]
    [InlineData(0xF0AF0402u, "bg-BG")]
    [InlineData(0x08090409u, "en-US")]
    [InlineData(0x08090809u, "en-GB")]
    public void TheTagIsTheLocaleName(uint hkl, string tag) => Assert.Equal(tag, LayoutNames.Read(Hkl(hkl)).Tag);

    [Fact]
    public void ALanguageWithoutALocaleNameIsTaggedByItsId()
    {
        Assert.Equal("lcid-2C00", LayoutNames.Tag("", 0x2C00));
        Assert.Equal("bg-BG", LayoutNames.Tag("bg-BG", 0x0402));
    }

    [Fact]
    public void LayoutsHaveNames()
    {
        Assert.NotEmpty(LayoutNames.Read(Hkl(0x04020402)).LanguageName);
        Assert.NotEmpty(LayoutNames.Read(Hkl(0x04090409)).LayoutName);
        Assert.NotEmpty(LayoutNames.Read(Hkl(0x04020402)).LayoutName);
        // found by its Layout Id
        Assert.NotEmpty(LayoutNames.Read(Hkl(0xF0AF0402)).LayoutName);
    }

    [Theory]
    [InlineData(0x04090409u, "00000409")]
    [InlineData(0x08090409u, "00000809")]
    [InlineData(0xE0010411u, "E0010411")]
    [InlineData(0x00000409u, "00000409")]
    [InlineData(0xF0AF0402u, null)]
    public void TheHighWordNamesTheLayoutsKey(uint hkl, string? key) => Assert.Equal(key, LayoutNames.KeyName(hkl));

    [Theory]
    [InlineData("en", (ushort)0x0409, "EN")]
    [InlineData("haw", (ushort)0x0475, "HAW")]
    [InlineData("", (ushort)0x2C00, "2C00")]
    public void TheCodeIsTheIsoNameInCapitalsOrTheLanguageIdInHex(string iso639, ushort language, string code) =>
        Assert.Equal(code, LayoutNames.Code(iso639, language));

    // the layout's key under Keyboard Layouts, a variant's found by its Layout Id
    [Theory]
    [InlineData(0x04020402u, "00000402")]
    [InlineData(0xF0AF0402u, "00040402")]
    [InlineData(0x04090409u, "00000409")]
    [InlineData(0x04090402u, "00000409")]
    public void TheKlidIsTheLayoutsKey(uint hkl, string klid) => Assert.Equal(klid, LayoutNames.Read(Hkl(hkl)).Klid);

    [Theory]
    [InlineData(0x0402, 0x00040402u, 0xF0AF0402u)]
    [InlineData(0x0402, 0x00000402u, 0x04020402u)]
    [InlineData(0x0402, 0x00000409u, 0x04090402u)]
    [InlineData(0x0411, 0xE0010411u, 0xE0010411u)]
    public void AKlidGivesTheHandleWindowsGivesTheLayout(ushort language, uint klid, uint hkl) =>
        Assert.Equal(Hkl(hkl), LayoutNames.Hkl(language, klid));

    // the language's name as Windows has it; the layouts' names; their short texts
    [Theory]
    // this PC's Bulgarian layouts, as Windows names them in English
    [InlineData("Bulgarian (Bulgaria)", "Bulgarian (Phonetic Traditional)|Bulgarian (Typewriter)", "pho|typ")]
    [InlineData("Bulgarian (Bulgaria)", "Bulgarian (Latin)|Bulgarian|Bulgarian (Typewriter)", "lat||typ")]
    // two that start alike take the initials of their words
    [InlineData("Bulgarian (Bulgaria)", "Bulgarian (Phonetic)|Bulgarian (Phonetic Traditional)|Bulgarian (Typewriter)",
        "pho|ptr|typ")]
    [InlineData("English (United States)", "US|United States-International|United States-Dvorak", "us|usi|usd")]
    [InlineData("Russian (Russia)", "Russian|Russian (Typewriter)|Russian - Mnemonic", "|typ|mne")]
    [InlineData("German (Germany)", "German|German (IBM)", "|ibm")]
    [InlineData("Greek (Greece)", "Greek|Greek (220)|Greek (319)", "|220|319")]
    // in another language's words, lower case too; a name without the language's gives its parentheses
    [InlineData("Български (България)", "Български (фонетична традиционна)|Bulgarian (Typewriter)", "фон|typ")]
    // the same short text still: a digit tells them apart
    [InlineData("Serbian (Latin, Serbia)", "Serbian (Latin)|Serbian (Latin) ", "la1|la2")]
    [InlineData("Bulgarian (Bulgaria)", "|", "1|2")]
    public void ALayoutsShortTextIsTheFirstLettersOfWhatItsNameAddsToTheLanguage(string language, string names,
        string texts) =>
        Assert.Equal(texts.Split('|'), LayoutNames.Abbreviations(language, names.Split('|')));

    [Fact]
    public void EachLayoutIsReadOnce() => Assert.Same(LayoutNames.For(Hkl(0x04090409)), LayoutNames.For(Hkl(0x04090409)));
}
