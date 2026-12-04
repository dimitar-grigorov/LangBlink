namespace AppUpdate;

public enum UpdateAction
{
    // Up to date, failed, or a version already announced.
    Nothing,
    // Ask about the version, or offer its page when there is no asset; the caller then records the version as
    // IUpdateState.NotifiedVersion.
    Announce,
    // Download and install the asset without asking.
    Install,
}

// What an automatic check leads to. A manual check is always answered, whatever it found (UPDATE-PROTOCOL.md,
// "Asking").
public static class UpdatePolicy
{
    public static UpdateAction Decide(CheckResult result, AppVersion? notifiedVersion, bool installWithoutAsking)
    {
        if (result.Status != CheckStatus.Available)
            return UpdateAction.Nothing;
        if (installWithoutAsking && result.Asset is not null)
            return UpdateAction.Install;
        // once per version, however many checks see it: after "Not now" the app does not ask about it again
        return result.Manifest!.Version == notifiedVersion ? UpdateAction.Nothing : UpdateAction.Announce;
    }
}
