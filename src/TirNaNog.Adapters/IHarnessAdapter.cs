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

    /// <summary>
    /// Die Felder der Nutzlast eines Signals, die der Adapter auswertet – in <see cref="Interpret"/>, beim
    /// Zuordnen eines Ereignisses zu einer Sitzung und beim Lesen des Verbrauchs –, als Pfade mit Punkt
    /// (<c>data.form.title</c>). Nur ihre Werte stehen in einer Aufzeichnung (Vertrag 0003, B5).
    /// </summary>
    IReadOnlyList<string> SignalFields { get; }

    /// <summary>Rückfall: Deutung der Terminal-Ausgabe; null, wenn der Adapter keine hat.</summary>
    IOutputHeuristic? Heuristic { get; }

    /// <summary>
    /// Erkennt Signale im Ausgabestrom; null, wenn die CLI dort keine sendet. Je Sitzung ein Leser, weil
    /// eine Steuerfolge über zwei Stücke der Ausgabe reichen kann.
    /// </summary>
    IStreamSignals? CreateStreamSignals();

    /// <summary>Beschreibt den Ereignisstrom des lokalen Servers der CLI; null, wenn es keinen gibt.</summary>
    EventFeed? Feed { get; }

    /// <summary>
    /// Die Sprache, in der diese CLI eine Modell-Quelle anspricht (<see cref="SourceApis"/>); null, wenn sie
    /// sich an keine Quelle auf diesem Rechner binden lässt (Vertrag 0004, Tabelle zur Bindung).
    /// </summary>
    string? SourceApi { get; }

    /// <summary>
    /// Was die CLI braucht, um statt mit ihrem Abo mit dieser Quelle und diesem Modell zu sprechen; null,
    /// wenn sie mit der Quelle nicht kann. Wählt nie selbst ein Modell (Regel 24).
    /// </summary>
    SourceBinding? Bind(SourceInfo source, string model);

    /// <summary>
    /// Warum die CLI mit dieser Quelle nicht kann, obwohl die Quelle ihre Sprache spricht; null, wenn der
    /// Adapter keinen eigenen Grund nennt.
    /// </summary>
    string? BindProblem(SourceInfo source) => null;

    /// <summary>
    /// Der eigene Schalter der CLI für ein Modell, wenn das Profil eines nennt und keine Quelle (E5 a);
    /// null, wenn sie keinen hat.
    /// </summary>
    IReadOnlyList<string>? ModelArguments(string model);

    /// <summary>Woher die CLI den Stand ihres Abos nennt (Vertrag 0005); null, wenn sie keinen nennt.</summary>
    UsageSource? Usage { get; }

    /// <summary>Woraus die CLI die Skills des Nutzers liest (Vertrag 0006, Befund).</summary>
    SkillReads Skills { get; }

    /// <summary>Wie die CLI ihre MCP-Einträge führt (Vertrag 0006, Regeln 16 bis 21); null, wenn sie kein MCP kennt.</summary>
    McpBinding? Mcp { get; }

    /// <summary>
    /// Tasten, die der Dienst zwischen getipptem Text und Enter schickt, damit die CLI das Enter als Absenden
    /// liest und nicht als Teil eines Einfügens; null, wenn sie nichts braucht (Vertrag 0003, Nachtrag S1).
    /// </summary>
    string? BeforeSubmit { get; }

    /// <summary>
    /// Wie sich die CLI installieren, aktualisieren und entfernen lässt (Vertrag 0008, Teil B). Der Adapter
    /// nennt nur Paketnamen und die eigenen Befehle der CLI; die Befehlszeile baut <see cref="MaintenanceRules"/>.
    /// </summary>
    HarnessUpkeep Upkeep { get; }
}

/// <summary>Was ein Adapter zur Verwaltung seiner CLI weiß.</summary>
/// <param name="Program">Das Programm der CLI, für ihren eigenen Befehl.</param>
/// <param name="Ways">Die Wege über einen Paketverwalter, je mit dem Paketnamen.</param>
/// <param name="UpdateArguments">Der eigene Befehl zum Aktualisieren; null: keiner.</param>
/// <param name="UninstallArguments">Der eigene Befehl zum Entfernen; null: keiner.</param>
/// <param name="Homepage">Die Seite mit der Anleitung; null: keine bekannt.</param>
/// <param name="KeyVariables">Schlüsselvariablen, die nur diese CLI liest; auch ihr eigener Befehl bekommt sie nicht.</param>
public sealed record HarnessUpkeep(
    string Program,
    IReadOnlyList<DescribedWay> Ways,
    IReadOnlyList<string>? UpdateArguments,
    IReadOnlyList<string>? UninstallArguments,
    string? Homepage,
    IReadOnlyList<string> KeyVariables)
{
    /// <summary>Eine CLI ohne Paket, ohne eigenen Befehl und ohne Seite.</summary>
    public static HarnessUpkeep None(string program) => new(program, [], null, null, null, []);
}

/// <summary>Eine Modell-Quelle, wie ein Adapter sie zum Binden sieht (Vertrag 0004).</summary>
/// <param name="Kind">"ollama", "llama-server", "strata" oder "compatible".</param>
/// <param name="Endpoint">Ohne Pfad; http auf diesem Rechner, bei <c>compatible</c> auch im Netz.</param>
/// <param name="Apis">Was die Quelle spricht.</param>
/// <param name="BasePath">Der Grundpfad einer <c>compatible</c>-Quelle; null bei den anderen Arten.</param>
/// <param name="KeyVariable">
/// Der Name der Variable mit dem Schlüssel; null: ohne Schlüssel. Den Wert bekommt kein Adapter zu sehen
/// (Vertrag 0008, N62). Liegt der Schlüssel im Schlüsselspeicher, steht hier der feste Name
/// <c>TIRNANOG_SOURCE_KEY</c> (Vertrag 0009, Regel 7).
/// </param>
public sealed record SourceInfo(
    string Kind, Uri Endpoint, IReadOnlyList<string> Apis, string? BasePath = null, string? KeyVariable = null)
{
    /// <summary>Die Adresse ohne Schrägstrich am Ende, etwa <c>http://127.0.0.1:11434</c>.</summary>
    public string Address => Endpoint.GetLeftPart(UriPartial.Authority);

    /// <summary>
    /// Die Adresse mit dem Pfad, hinter den eine CLI für die Sprachen von OpenAI ihre Aufrufe hängt: der
    /// Grundpfad der Quelle, sonst <c>/v1</c> wie bei den Quellen auf diesem Rechner (Vertrag 0004, B1).
    /// </summary>
    public string OpenAiBase => SourceRules.BaseUrl(Address, BasePath ?? SourceRules.DefaultBasePath);

    /// <summary>
    /// Die Adresse, hinter die eine CLI für die Sprache von Anthropic selbst <c>/v1/messages</c> hängt
    /// (Vertrag 0008, N58): ohne Grundpfad die bloße Adresse, sonst Adresse und Grundpfad ohne das
    /// <c>/v1</c> am Ende. null, wenn der Grundpfad nicht auf <c>/v1</c> endet.
    /// </summary>
    public string? AnthropicBase
    {
        get
        {
            const string Version = "/v1";
            if (BasePath is null)
            {
                return Address;
            }

            return BasePath.EndsWith(Version, StringComparison.Ordinal) ? Address + BasePath[..^Version.Length] : null;
        }
    }
}

/// <summary>Was ein Adapter zum Start beiträgt, damit die CLI auf eine Quelle zeigt.</summary>
/// <param name="Environment">null als Wert entfernt die Variable.</param>
public sealed record SourceBinding(
    IReadOnlyList<string> Arguments,
    IReadOnlyDictionary<string, string?> Environment,
    IReadOnlyList<LaunchFile> Files)
{
    /// <summary>Keine Variable bekommt einen Schlüssel.</summary>
    public static IReadOnlyDictionary<string, string> NoSecrets { get; } = new Dictionary<string, string>();

    /// <summary>
    /// Variablen, die den <b>Wert</b> einer anderen bekommen: Name der Variable der CLI, dann Name der
    /// Schlüsselvariable der Quelle. Der Adapter nennt nur Namen; den Wert liest erst der Dienst, beim Start,
    /// und setzt ihn nur in die Umgebung des gestarteten Prozesses (Vertrag 0008, Regel 23 und N62).
    /// </summary>
    public IReadOnlyDictionary<string, string> Secrets { get; init; } = NoSecrets;

    /// <summary>
    /// Die CLI hat den <b>Namen</b> der Schlüsselvariable der Quelle bekommen und liest sie selbst (Codex:
    /// <c>env_key</c>; OpenCode: <c>{env:…}</c>). Liegt der Schlüssel im Schlüsselspeicher, setzt der Dienst
    /// dafür <c>TIRNANOG_SOURCE_KEY</c> in genau dieser Sitzung (Vertrag 0009, Regel 7).
    /// </summary>
    public bool ReadsKeyVariable { get; init; }
}

/// <summary>Ergebnis von <see cref="IHarnessAdapter.Detect"/>.</summary>
/// <param name="VersionChecked">false: der Adapter ist nicht gegen diese Hauptfassung geprüft.</param>
public sealed record HarnessInfo(bool Installed, string? Version, string? Path, bool VersionChecked)
{
    /// <summary>
    /// Was der Dienst über eine abgeschaltete CLI weiß (Vertrag 0008, Regel 14): nichts, denn er sucht sie
    /// nicht und fragt sie nicht. Sie gilt deshalb überall als nicht installiert.
    /// </summary>
    public static HarnessInfo Off { get; } = new(Installed: false, Version: null, Path: null, VersionChecked: true) { Disabled = true };

    /// <summary>true: die CLI ist im Hub abgeschaltet; <see cref="IHarnessAdapter.Detect"/> lief nicht.</summary>
    public bool Disabled { get; init; }
}

/// <param name="SignalProgram">Voller Pfad von tirnanog.exe; sein Ordner steht vorn im PATH der Sitzung.</param>
/// <param name="Source">Die Quelle des Profils; null: die CLI läuft mit ihrem eigenen Abo.</param>
/// <param name="Model">Das Modell, das das Profil nennt; null: die CLI wählt.</param>
/// <param name="StatusLine">
/// true: der Adapter gibt der CLI die Statuszeile des Hubs mit (Vertrag 0005, Regel 3). Der Dienst setzt das
/// nur für Sitzungen über das Abo und nur, wenn der Nutzer keine eigene Statuszeile hat (V1 a).
/// </param>
public sealed record LaunchRequest(
    string SessionId,
    string Token,
    string Cwd,
    Profile Profile,
    string DataDir,
    int Cols,
    int Rows,
    string SignalProgram,
    SourceInfo? Source = null,
    string? Model = null,
    bool StatusLine = false)
{
    /// <summary>Der Ordner, in den der Dienst die Dateien dieser Sitzung legt.</summary>
    public string SessionDir => Path.Combine(DataDir, LaunchFile.Folder, SessionId);
}

/// <param name="Environment">Änderungen an der Umgebung; null heißt: Variable entfernen.</param>
/// <param name="Notices">Hinweise für hub.notice, etwa entfernte Schlüsselvariablen.</param>
/// <param name="Files">Dateien, die der Dienst vor dem Start ablegt.</param>
/// <param name="HarnessSessionId">Kennung, die der Adapter der CLI vorgibt; null, wenn die CLI sie wählt.</param>
public sealed record LaunchSpec(
    string Program,
    IReadOnlyList<string> Arguments,
    IReadOnlyDictionary<string, string?> Environment,
    IReadOnlyList<string> Notices,
    IReadOnlyList<LaunchFile> Files,
    string? HarnessSessionId)
{
    /// <summary>
    /// Variablen, die der Dienst beim Start mit dem Wert einer Schlüsselvariable füllt: Name der Variable
    /// der CLI, dann Name der Schlüsselvariable (<see cref="SourceBinding.Secrets"/>). Hier stehen nur Namen.
    /// </summary>
    public IReadOnlyDictionary<string, string> Secrets { get; init; } = SourceBinding.NoSecrets;

    /// <summary>Die CLI liest die Schlüsselvariable der Quelle selbst (<see cref="SourceBinding.ReadsKeyVariable"/>).</summary>
    public bool ReadsKeyVariable { get; init; }
}

/// <summary>Eine Datei für den Start: Pfad unter DataDir\sessions\&lt;SessionId&gt;\ und Inhalt.</summary>
public sealed record LaunchFile(string RelativePath, string Content)
{
    /// <summary>Der Ordner unter dem Datenordner, in dem je Sitzung ein Unterordner liegt.</summary>
    public const string Folder = "sessions";
}

/// <summary>Liest Signale aus dem Ausgabestrom einer Sitzung (Vertrag 0003, B1: Terminal-Strom).</summary>
public interface IStreamSignals
{
    /// <summary>Bekommt die Ausgabe in Stücken, in der Reihenfolge, in der die CLI sie schreibt.</summary>
    IReadOnlyList<Signal> Read(ReadOnlySpan<byte> output);
}

/// <summary>
/// Beschreibt den Ereignisstrom eines CLI-eigenen Dienstes auf diesem Rechner (Vertrag 0003, B1 und E2).
/// Der Adapter liest und verbindet nichts; er sagt dem Dienst, wo die Anmeldedatei liegt, und deutet, was
/// der Dienst ihm daraus und aus dem Strom reicht.
/// </summary>
public abstract class EventFeed
{
    /// <summary>Pfad der Anmeldedatei, relativ zum Benutzerordner.</summary>
    public abstract string RegistrationFile { get; }

    /// <summary>Liest Adresse und Zugang aus dem Inhalt der Anmeldedatei; null, wenn er unbrauchbar ist.</summary>
    public abstract FeedEndpoint? Locate(string registration);

    /// <summary>Deutet eine Meldung des Stroms; null, wenn sie keine Sitzung betrifft.</summary>
    public abstract FeedEvent? Read(string message);
}

/// <summary>
/// Wohin der Dienst sich für den Ereignisstrom verbindet. Mit Absicht kein record: der Zugang darf in
/// keiner Textdarstellung auftauchen.
/// </summary>
public sealed class FeedEndpoint(Uri events, string? user, string? password)
{
    public Uri Events { get; } = events;

    public string? User { get; } = user;

    public string? Password { get; } = password;

    public override string ToString() => $"{Events.Scheme}://{Events.Host}:{Events.Port}";
}

/// <param name="HarnessSessionId">Die Sitzung der CLI, die die Meldung betrifft.</param>
/// <param name="ParentSessionId">Gesetzt, wenn die Meldung eine Unter-Sitzung dieser Sitzung anlegt.</param>
/// <param name="Signal">Das Signal für <see cref="IHarnessAdapter.Interpret"/>; null, wenn es keines ist.</param>
/// <param name="OwnOnly">
/// true: das Signal gilt nur für die Sitzung selbst und nicht für die, die sie als Unter-Sitzung gestartet hat.
/// </param>
public sealed record FeedEvent(string HarnessSessionId, string? ParentSessionId, Signal? Signal, bool OwnOnly);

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
    /// Führt einen Befehl ohne Terminal aus und liefert seine Ausgabe; null bei Fehler oder Zeitüberschreitung.
    /// Nur für Befehle ohne Modell-Aufruf (ADR 0001): Auskunft, und nach Freigabe die <c>mcp</c>-Befehle einer
    /// CLI (Vertrag 0006, Regel 19).
    /// </summary>
    string? Query(string path, IReadOnlyList<string> arguments, TimeSpan timeout);

    /// <summary>
    /// Wie <see cref="Query"/>, mit dem Exitcode: für Befehle, bei denen die Ausgabe allein nicht sagt, ob sie
    /// gelungen sind – die <c>mcp</c>-Befehle, die eine CLI ändern (Vertrag 0006, N34). null, wenn der Befehl
    /// nicht startete oder in der Frist nicht endete. War nur seine Ausgabe danach nicht noch einmal
    /// innerhalb der Frist zu Ende, etwa weil ein Kindprozess sie offen hält (N35), kommt der Exitcode ohne
    /// Ausgabe (N38).
    /// </summary>
    CommandResult? Run(string path, IReadOnlyList<string> arguments, TimeSpan timeout);

    string? GetVariable(string name);
}

/// <summary>Was ein Befehl ohne Terminal hinterlassen hat.</summary>
/// <param name="Output">
/// Die Standardausgabe; ist sie leer, die Fehlerausgabe. null, wenn die Ausgabe nicht zu Ende gelesen ist:
/// dann gibt es auch den Teil nicht, der schon da war (Vertrag 0006, N35 und N38).
/// </param>
/// <param name="ExitCode">0, wenn der Befehl sich als gelungen meldet.</param>
public sealed record CommandResult(string? Output, int ExitCode);
