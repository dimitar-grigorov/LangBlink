using AppUpdate;
using LangBlink.Updates;

namespace LangBlink.Tests;

public class UpdatePagesTests
{
    [Fact]
    public void TheQuestionNamesTheNewVersionAndOffersUpdateAndNotNowWithTheLink()
    {
        DialogPage page = UpdatePages.Question("0.1.0", "0.2.0", "Flags next to the code.", hasAsset: true, ready: false,
            asked: true);
        Assert.Equal("LangBlink 0.2.0 is available", page.Instruction);
        Assert.StartsWith("LangBlink will download version 0.2.0, verify it and restart.", page.Content);
        Assert.EndsWith("\n\nFlags next to the code.", page.Content);
        Assert.Equal([(UpdateDialog.IdUpdate, Strings.ButtonUpdate), (UpdateDialog.IdNotNow, Strings.ButtonNotNow)],
            page.Buttons);
        Assert.Equal(UpdateDialog.IdUpdate, page.DefaultButton);
        Assert.Equal("<a href=\"page\">What is new in 0.2.0</a>", page.Footer);
        Assert.False(page.Warning);
    }

    [Fact]
    public void AVersionThisCopyCannotInstallOffersItsPage()
    {
        DialogPage page = UpdatePages.Question("0.1.0", "0.2.0", null, hasAsset: false, ready: false, asked: true);
        Assert.Equal(Strings.UpdateCannotInstall("0.1.0"), page.Content);
        Assert.Equal(UpdateDialog.IdOpenPage, page.Buttons[0].Id);
        Assert.DoesNotContain(page.Buttons, b => b.Id == UpdateDialog.IdUpdate);
    }

    // A question nobody asked for must not install on a key typed for another window.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AQuestionThatOpenedOnItsOwnSaysNotNowToEnterAndToLetters(bool hasAsset)
    {
        DialogPage page = UpdatePages.Question("0.1.0", "0.2.0", null, hasAsset, ready: false, asked: false);
        Assert.Equal(UpdateDialog.IdNotNow, page.DefaultButton);
        Assert.Equal((UpdateDialog.IdNotNow, Strings.ButtonNotNow), page.Buttons[1]);
        Assert.Equal(hasAsset ? UpdateDialog.IdUpdate : UpdateDialog.IdOpenPage, page.Buttons[0].Id);
        Assert.DoesNotContain('&', page.Buttons[0].Text);
        Assert.Equal(hasAsset ? "Update and restart" : "Open the release page", page.Buttons[0].Text);
    }

    [Fact]
    public void ADownloadedVersionSaysSo() =>
        Assert.StartsWith(Strings.UpdateReady("0.2.0"),
            UpdatePages.Question("0.1.0", "0.2.0", "notes", hasAsset: true, ready: true, asked: true).Content);

    [Theory]
    // the task dialog with hyperlinks would make this a link to anywhere
    [InlineData("<a href=\"https://evil.example\">click</a>", "＜a href=\"https://evil.example\">click＜/a>")]
    [InlineData("  Fixes.  ", "Fixes.")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void NotesFromTheNetworkAreShownAsPlainText(string? notes, string shown) =>
        Assert.Equal(shown, UpdatePages.Plain(notes));

    [Fact]
    public void LongNotesAreCut()
    {
        string shown = UpdatePages.Plain(new string('x', 2000));
        Assert.Equal(Tuning.NotesShownChars, shown.Length);
        Assert.EndsWith("...", shown);
    }

    [Fact]
    public void AnErrorPageHasItsDetailsBehindSeeDetailsAndTryAgainOnlyWhenItCanHelp()
    {
        DialogPage failed = UpdatePages.InstallFailed("Why.", "<a>detail</a>", canRetry: true);
        Assert.True(failed.Warning);
        Assert.Equal("Why. " + Strings.UpdateTryLater, failed.Content);
        Assert.Equal("＜a>detail＜/a>", failed.Details);
        Assert.Equal([UpdateDialog.IdTryAgain, UpdateDialog.IdOpenPage, UpdateDialog.IdCancel], failed.Buttons.Select(b => b.Id));
        Assert.Equal([UpdateDialog.IdOpenPage, UpdateDialog.IdCancel],
            UpdatePages.InstallFailed("Why.", null, canRetry: false).Buttons.Select(b => b.Id));
        DialogPage check = UpdatePages.CheckFailed("Why.", null);
        Assert.Equal(Strings.CheckFailedTitle, check.Instruction);
        Assert.Equal([UpdateDialog.IdCheckAgain, UpdateDialog.IdCancel], check.Buttons.Select(b => b.Id));
        Assert.Null(check.Details);
    }

    // The errors the network's faults end in (AppUpdate.Tests' NetworkFaultTests) each have a sentence of their own.
    [Theory]
    [InlineData(UpdateError.Network, "could not be reached")]
    [InlineData(UpdateError.HttpStatus, "answered with an error")]
    [InlineData(UpdateError.TooLarge, "release")]
    public void TheCheckFailedPageExplainsTheTransferFailure(UpdateError error, string reason)
    {
        DialogPage page = UpdatePages.CheckFailed(Strings.UpdateFailure(error), null);
        Assert.Contains(reason, page.Content, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheDownloadShowsItsProgressAndOnlyCancel()
    {
        DialogPage page = UpdatePages.Downloading("0.2.0", 1_433_600);
        Assert.True(page.Progress);
        Assert.Equal("Downloading 0 KB of 1.3 MB", page.Content);
        Assert.Equal([(UpdateDialog.IdCancel, Strings.ButtonCancel)], page.Buttons);
    }

    [Theory]
    [InlineData(0, "0 KB")]
    [InlineData(1023, "0 KB")]
    [InlineData(524_288, "512 KB")]
    [InlineData(1_048_576, "1.0 MB")]
    [InlineData(1_697_280, "1.6 MB")]
    [InlineData(104_857_600, "100.0 MB")]
    public void SizesAreKilobytesThenMegabytesWithOneDecimal(long bytes, string text) =>
        Assert.Equal(text, UpdatePages.Size(bytes));

    [Theory]
    [InlineData(0, 100, 0)]
    [InlineData(50, 100, 500)]
    [InlineData(100, 100, 1000)]
    [InlineData(150, 100, 1000)]
    [InlineData(10, 0, 0)]
    public void TheBarGoesFromZeroToTheRange(long received, long total, int position) =>
        Assert.Equal(position, UpdatePages.Position(received, total));
}
