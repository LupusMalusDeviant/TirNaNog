using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TirNaNog.Core;

/// <summary>Eine Sitzung, wie sie über das Protokoll geht (Vertrag 0002, Datentyp Session).</summary>
/// <param name="Worktree">Der Worktree, in dem sie läuft (Vertrag 0004); sonst null.</param>
/// <param name="Billing">
/// Worüber sie beim Start lief; ändert sich nicht, wenn das Profil später geändert oder gelöscht wird. null
/// bei Sitzungen aus einer Fassung vor Stufe C.
/// </param>
/// <param name="SourceId">Die Quelle, an die sie beim Start gebunden wurde; sonst null.</param>
/// <param name="Model">Das Modell, das ihr Profil beim Start nannte; sonst null.</param>
public sealed record Session(
    string Id,
    string Title,
    string ProfileId,
    string HarnessId,
    string? ProjectId,
    string Cwd,
    SessionState State,
    DateTimeOffset StateSince,
    string? StateDetail,
    StateSource StateSource,
    bool Attention,
    int? Pid,
    string? HarnessSessionId,
    DateTimeOffset CreatedAt,
    DateTimeOffset LastActivityAt,
    DateTimeOffset? EndedAt,
    int? ExitCode,
    string? Worktree = null,
    Billing? Billing = null,
    string? SourceId = null,
    string? Model = null)
{
    private readonly IReadOnlyList<GateBlock> _gates = [];

    /// <summary>
    /// Offene Sperren von Hausregeln, die neueste zuerst; sonst leer (Vertrag 0007). Nie null: eine Sitzung,
    /// die vor diesem Vertrag abgelegt wurde, nennt das Feld nicht und liest sich leer zurück.
    /// </summary>
    [AllowNull]
    public IReadOnlyList<GateBlock> Gates
    {
        get => _gates;
        init => _gates = value ?? [];
    }

    /// <summary>
    /// Gesetzt, wenn in der Sitzung ein Verwaltungsbefehl läuft oder lief (Vertrag 0008, Regel 9). Sie hat
    /// dann kein Profil (<see cref="ProfileId"/> ist leer) und lässt sich nicht fortsetzen.
    /// </summary>
    public SessionMaintenance? Maintenance { get; init; }
}

/// <summary>Was ein Harness kann; die Oberfläche richtet sich danach.</summary>
public sealed record HarnessCapabilities(bool Signals, bool Resume, bool Usage, bool Skills = false, bool Mcp = false);

/// <summary>Woher der Hub eine CLI kennt (Vertrag 0008).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<HarnessOrigin>))]
public enum HarnessOrigin
{
    /// <summary>Ein Adapter im Code.</summary>
    [JsonStringEnumMemberName("builtin")]
    BuiltIn,

    /// <summary>Eine Beschreibung aus dem Katalog, der neben dem Programm liegt.</summary>
    [JsonStringEnumMemberName("catalog")]
    Catalog,

    /// <summary>Eine Beschreibung, die der Nutzer aufgenommen hat.</summary>
    [JsonStringEnumMemberName("own")]
    Own,
}

/// <summary>
/// Eine Agent-CLI auf diesem Rechner (Vertrag 0002, Datentyp Harness; erweitert durch Vertrag 0008).
/// </summary>
public sealed record Harness(
    string Id,
    string Name,
    bool Installed,
    string? Version,
    string? Path,
    HarnessCapabilities Capabilities)
{
    private readonly IReadOnlyList<HarnessWay> _ways = [];

    public HarnessOrigin Origin { get; init; }

    /// <summary>Der Weg, auf dem sie installiert ist; null: unbekannt (Vertrag 0008, Regel 10).</summary>
    public string? Way { get; init; }

    /// <summary>Die Wege, die Beschreibung oder Adapter nennen. Nie null.</summary>
    [AllowNull]
    public IReadOnlyList<HarnessWay> Ways
    {
        get => _ways;
        init => _ways = value ?? [];
    }

    /// <summary>Die neueste Fassung laut Paketverwalter; nur nach <c>harness.check</c> (Regel 17).</summary>
    public string? Latest { get; init; }

    public DateTimeOffset? LatestCheckedAt { get; init; }

    /// <summary>false: abgeschaltet (Vertrag 0008, Regel 14). Der Dienst nennt das Feld immer.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>Die Seite der CLI, wenn ihre Beschreibung eine nennt.</summary>
    public string? Homepage { get; init; }

    /// <summary>Warum die Beschreibung nicht benutzt wird; sonst null.</summary>
    public string? Problem { get; init; }

    /// <summary>
    /// Gleich ist, was dasselbe sagt: die Wege zählen nach ihrem Inhalt, nicht danach, ob es dieselbe Liste
    /// ist. Ohne das wäre eine CLI nie gleich der, die der Dienst im nächsten Moment noch einmal nennt.
    /// </summary>
    public bool Equals(Harness? other) =>
        other is not null
        && Id == other.Id
        && Name == other.Name
        && Installed == other.Installed
        && Version == other.Version
        && Path == other.Path
        && Capabilities == other.Capabilities
        && Origin == other.Origin
        && Enabled == other.Enabled
        && Homepage == other.Homepage
        && Problem == other.Problem
        && Way == other.Way
        && Latest == other.Latest
        && LatestCheckedAt == other.LatestCheckedAt
        && Ways.SequenceEqual(other.Ways);

    public override int GetHashCode() =>
        HashCode.Combine(Id, Name, Installed, Version, Path, Way, Latest, Ways.Count);
}

/// <summary>
/// Startbare Kombination aus Harness, Quelle und Modell (Vertrag 0004, Datentyp Profile; ersetzt die Fassung
/// aus Vertrag 0002).
/// </summary>
/// <param name="Billing">Abgeleitet, nicht einstellbar (Regel 19).</param>
/// <param name="Reason">Warum das Profil nicht startbar ist; sonst null.</param>
public sealed record Profile(
    string Id,
    string Name,
    string HarnessId,
    Billing Billing,
    bool Startable,
    string? Reason)
{
    /// <summary>null: die CLI läuft mit ihrem eigenen Abo.</summary>
    public string? SourceId { get; init; }

    /// <summary>null: die CLI wählt; Pflicht, wenn <see cref="SourceId"/> gesetzt ist.</summary>
    public string? Model { get; init; }

    /// <summary>Zusätzlich zu den Argumenten des Adapters.</summary>
    public IReadOnlyList<string> Arguments { get; init; } = [];

    /// <summary>Zusätzlich zur Umgebung des Dienstes; null als Wert entfernt die Variable.</summary>
    public IReadOnlyDictionary<string, string?> Environment { get; init; } = ProfileRules.NoEnvironment;

    /// <summary>true: fest eingebaut, nicht änder- oder löschbar, aber kopierbar.</summary>
    public bool BuiltIn { get; init; }
}

/// <summary>Meldung einer CLI: Ereignisname und das unveränderte JSON, das sie dem Hook mitgibt.</summary>
public sealed record Signal(string Event, JsonElement? Payload);
