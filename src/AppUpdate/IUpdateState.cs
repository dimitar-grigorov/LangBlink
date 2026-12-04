namespace AppUpdate;

// What the client keeps between runs (UPDATE-PROTOCOL.md, "State the client keeps"); null for a value never written.
public interface IUpdateState
{
    // The last successful check, or a new install's first start (UpdateSchedule.StampFirstStart).
    DateTimeOffset? LastCheck { get; set; }
    // The version last announced, so that it is announced once.
    AppVersion? NotifiedVersion { get; set; }
    // The version that last ran, to greet a first run and to report "updated from".
    AppVersion? LastVersion { get; set; }
}
