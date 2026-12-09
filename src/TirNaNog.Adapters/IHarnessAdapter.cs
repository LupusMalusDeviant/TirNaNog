using TirNaNog.Core;

namespace TirNaNog.Adapters;

/// <summary>
/// Alles, was der Dienst über eine bestimmte Agent-CLI wissen muss (Vertrag 0003). Ein Adapter schreibt
/// nichts und startet keine Sitzung; er liefert Startangaben und deutet Signale.
/// </summary>
public interface IHarnessAdapter
{
    /// <summary>"claude", "codex", "opencode", "agy", "generic".</summary>
    string Id { get; }

    /// <summary>Name für die Anzeige.</summary>
    string Name { get; }

    /// <summary>Was der Adapter in dieser Fassung kann.</summary>
    HarnessCapabilities Capabilities { get; }

    /// <summary>Ist die CLI installiert, wo, in welcher Fassung? Führt nur Auskunftsbefehle aus.</summary>
    HarnessInfo Detect();

    /// <summary>Programm, Argumente und Umgebung für eine neue interaktive Sitzung.</summary>
    LaunchSpec BuildLaunch(LaunchRequest request);

    /// <summary>Dasselbe zum Fortsetzen; null, wenn die CLI das nicht kann oder die Kennung fehlt.</summary>
    LaunchSpec? BuildResume(Session ended, LaunchRequest request);

    /// <summary>Signal der CLI zu Zustandswechsel; null, wenn das Signal nichts ändert.</summary>
    StateChange? Interpret(Signal signal);

    /// <summary>Rückfall: Deutung der Terminal-Ausgabe; null, wenn der Adapter keine hat.</summary>
    IOutputHeuristic? Heuristic { get; }
}

/// <summary>Ergebnis von <see cref="IHarnessAdapter.Detect"/>.</summary>
/// <param name="VersionChecked">false: der Adapter ist nicht gegen diese Hauptfassung geprüft.</param>
public sealed record HarnessInfo(bool Installed, string? Version, string? Path, bool VersionChecked);

public sealed record LaunchRequest(
    string SessionId,
    string Token,
    string Cwd,
    Profile Profile,
    string DataDir,
    int Cols,
    int Rows);

/// <param name="Environment">Änderungen an der Umgebung; null heißt: Variable entfernen.</param>
/// <param name="Notices">Hinweise für hub.notice, etwa entfernte Schlüsselvariablen.</param>
public sealed record LaunchSpec(
    string Program,
    IReadOnlyList<string> Arguments,
    IReadOnlyDictionary<string, string?> Environment,
    IReadOnlyList<string> Notices);

/// <summary>Deutet die Terminal-Ausgabe, wenn eine CLI keine Signale liefert.</summary>
public interface IOutputHeuristic
{
    /// <summary>
    /// Bekommt die Ausgabe in Stücken, und in Ruhe einmal je Sekunde ein leeres Stück. Meldet höchstens
    /// idle, working oder blocked.
    /// </summary>
    StateChange? Observe(ReadOnlySpan<byte> output, TimeSpan sinceLastOutput);
}

/// <summary>Was ein Adapter vom Rechner sehen darf: Programme finden, Auskunft holen, Umgebung lesen.</summary>
public interface IHost
{
    /// <summary>Voller Pfad eines Programms, wie die Shell es fände; null, wenn es fehlt.</summary>
    string? Resolve(string program);

    /// <summary>
    /// Führt einen Auskunftsbefehl aus und liefert seine Ausgabe; null bei Fehler oder Zeitüberschreitung.
    /// Nur für Befehle ohne Modell-Aufruf (ADR 0001).
    /// </summary>
    string? Query(string path, IReadOnlyList<string> arguments, TimeSpan timeout);

    string? GetVariable(string name);
}
