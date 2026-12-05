namespace LangBlink.Updates;

// The update dialog's pages, built from what the controller knows; pure, so the tests read them.
internal static class UpdatePages
{
    // The page asking about a newer version. hasAsset: this copy can install it; ready: it is downloaded already;
    // asked: the user asked for it, else it opened on its own and Enter, Space or a typed letter only say "Not now".
    public static DialogPage Question(string running, string version, string? notes, bool hasAsset, bool ready,
        bool asked)
    {
        string text = !hasAsset ? Strings.UpdateCannotInstall(running)
            : ready ? Strings.UpdateReady(version) : Strings.UpdateQuestion(version);
        string shown = Plain(notes);
        (int Id, string Text) action = hasAsset ? (UpdateDialog.IdUpdate, Strings.ButtonUpdate)
            : (UpdateDialog.IdOpenPage, Strings.ButtonOpenPage);
        return new()
        {
            Instruction = Strings.UpdateAvailable(version),
            Content = shown.Length > 0 ? text + "\n\n" + shown : text,
            Footer = Strings.UpdateWhatIsNew(version),
            Buttons = [asked ? action : (action.Id, action.Text.Replace("&", "")), (UpdateDialog.IdNotNow, Strings.ButtonNotNow)],
            DefaultButton = asked ? action.Id : UpdateDialog.IdNotNow,
        };
    }

    public static DialogPage Downloading(string version, long total) => new()
    {
        Instruction = Strings.UpdateDownloadingTitle(version),
        Content = Strings.UpdateDownloading(Size(0), Size(total)),
        Buttons = [(UpdateDialog.IdCancel, Strings.ButtonCancel)],
        Progress = true,
    };

    // canRetry: the version has a file to download again.
    public static DialogPage InstallFailed(string why, string? detail, bool canRetry) => new()
    {
        Instruction = Strings.UpdateFailedTitle,
        Content = why + " " + Strings.UpdateTryLater,
        Details = detail is null ? null : Plain(detail, int.MaxValue),
        Buttons = canRetry
            ? [(UpdateDialog.IdTryAgain, Strings.ButtonTryAgain), (UpdateDialog.IdOpenPage, Strings.ButtonOpenPage),
                (UpdateDialog.IdCancel, Strings.ButtonClose)]
            : [(UpdateDialog.IdOpenPage, Strings.ButtonOpenPage), (UpdateDialog.IdCancel, Strings.ButtonClose)],
        DefaultButton = canRetry ? UpdateDialog.IdTryAgain : UpdateDialog.IdOpenPage,
        Warning = true,
    };

    public static DialogPage CheckFailed(string why, string? detail) => new()
    {
        Instruction = Strings.CheckFailedTitle,
        Content = why,
        Details = detail is null ? null : Plain(detail, int.MaxValue),
        Buttons = [(UpdateDialog.IdTryAgain, Strings.ButtonTryAgain), (UpdateDialog.IdCancel, Strings.ButtonClose)],
        DefaultButton = UpdateDialog.IdTryAgain,
        Warning = true,
    };

    public static DialogPage Answer(string instruction, string content) => new()
    {
        Instruction = instruction,
        Content = content,
        Buttons = [(UpdateDialog.IdCancel, Strings.ButtonClose)],
    };

    // Text from the network as plain text: with hyperlinks on, the task dialog would read "<a href=...>" in it as a
    // link, so '<' becomes the full-width sign, which looks alike and means nothing to it. Long notes are cut.
    public static string Plain(string? text, int max = Tuning.NotesShownChars)
    {
        if (string.IsNullOrWhiteSpace(text))
            return "";
        text = text.Trim().Replace('<', '＜');
        return text.Length <= max ? text : text[..(max - 3)].TrimEnd() + "...";
    }

    // 512 KB, 1.3 MB: without a floating-point format, which would add its code to the exe.
    public static string Size(long bytes)
    {
        if (bytes < 1024 * 1024)
            return $"{bytes / 1024} KB";
        long tenths = bytes * 10 / (1024 * 1024);
        return $"{tenths / 10}.{tenths % 10} MB";
    }

    // How far the download is, from 0 to UpdateDialog.ProgressRange.
    public static int Position(long received, long total) =>
        total <= 0 ? 0 : (int)Math.Clamp(received * UpdateDialog.ProgressRange / total, 0, UpdateDialog.ProgressRange);
}
