using System.Text.Json;

namespace TirNaNog.Core;

/// <summary>Eine Sitzung, wie sie über das Protokoll geht (Vertrag 0002, Datentyp Session).</summary>
/// <param name="Worktree">Der Worktree, in dem sie läuft (Vertrag 0004); sonst null.</param>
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
    string? Worktree = null);

/// <summary>Was ein Harness kann; die Oberfläche richtet sich danach.</summary>
public sealed record HarnessCapabilities(bool Signals, bool Resume, bool Usage);

/// <summary>Eine Agent-CLI auf diesem Rechner (Vertrag 0002, Datentyp Harness).</summary>
public sealed record Harness(
    string Id,
    string Name,
    bool Installed,
    string? Version,
    string? Path,
    HarnessCapabilities Capabilities);

/// <summary>Startbare Kombination aus Harness und Abrechnung (Vertrag 0002, Datentyp Profile).</summary>
public sealed record Profile(
    string Id,
    string Name,
    string HarnessId,
    Billing Billing,
    bool Startable,
    string? Reason);

/// <summary>Meldung einer CLI: Ereignisname und das unveränderte JSON, das sie dem Hook mitgibt.</summary>
public sealed record Signal(string Event, JsonElement? Payload);
