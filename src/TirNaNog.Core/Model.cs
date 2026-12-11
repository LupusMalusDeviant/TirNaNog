using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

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
}

/// <summary>Was ein Harness kann; die Oberfläche richtet sich danach.</summary>
public sealed record HarnessCapabilities(bool Signals, bool Resume, bool Usage, bool Skills = false, bool Mcp = false);

/// <summary>Eine Agent-CLI auf diesem Rechner (Vertrag 0002, Datentyp Harness).</summary>
public sealed record Harness(
    string Id,
    string Name,
    bool Installed,
    string? Version,
    string? Path,
    HarnessCapabilities Capabilities);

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
