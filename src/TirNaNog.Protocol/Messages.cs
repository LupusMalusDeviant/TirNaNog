using System.Text.Json;
using System.Text.Json.Serialization;
using TirNaNog.Core;

namespace TirNaNog.Protocol;

/// <summary>Fassung des Protokolls. Sie steigt nur bei unverträglichen Änderungen.</summary>
public static class ProtocolVersion
{
    // 2: mcp.apply verlangt die gezeigte Befehlszeile, mcp.remove den gezeigten Eintrag (Vertrag 0006, Nachtrag
    // vom 2026-12-12). Ein Dienst der Fassung 1 nähme die Freigabe ohne diese Bindung an.
    public const int Current = 2;
}

/// <summary>Methoden und Mitteilungen aus Vertrag 0002.</summary>
public static class Methods
{
    public const string HubHello = "hub.hello";
    public const string HubShutdown = "hub.shutdown";
    public const string HarnessList = "harness.list";
    public const string ProfileList = "profile.list";
    public const string ProfileCreate = "profile.create";
    public const string ProfileUpdate = "profile.update";
    public const string ProfileRemove = "profile.remove";
    public const string SessionList = "session.list";
    public const string SessionGet = "session.get";
    public const string SessionCreate = "session.create";
    public const string SessionAttach = "session.attach";
    public const string SessionDetach = "session.detach";
    public const string SessionResize = "session.resize";
    public const string SessionSendText = "session.sendText";
    public const string SessionMarkSeen = "session.markSeen";
    public const string SessionStop = "session.stop";
    public const string SessionResume = "session.resume";
    public const string SessionRemove = "session.remove";
    public const string SignalReport = "signal.report";

    // Vertrag 0004
    public const string ProjectList = "project.list";
    public const string ProjectAdd = "project.add";
    public const string ProjectUpdate = "project.update";
    public const string ProjectRemove = "project.remove";
    public const string WorktreeList = "worktree.list";
    public const string WorktreeCreate = "worktree.create";
    public const string WorktreeRemove = "worktree.remove";
    public const string SourceList = "source.list";
    public const string SourceAdd = "source.add";
    public const string SourceUpdate = "source.update";
    public const string SourceRemove = "source.remove";
    public const string SourceRefresh = "source.refresh";
    public const string SourceStart = "source.start";
    public const string SourceStop = "source.stop";

    // Vertrag 0009
    public const string SourceSetKey = "source.setKey";
    public const string SourceClearKey = "source.clearKey";
    public const string SecretsStatus = "secrets.status";
    public const string SecretsSetPassword = "secrets.setPassword";
    public const string SecretsUnlock = "secrets.unlock";
    public const string SecretsLock = "secrets.lock";
    public const string SecretsReset = "secrets.reset";

    // Vertrag 0005
    public const string UsageList = "usage.list";
    public const string UsageRefresh = "usage.refresh";

    // Vertrag 0006
    public const string SkillsStatus = "skills.status";
    public const string SkillsApply = "skills.apply";
    public const string SkillsExclude = "skills.exclude";
    public const string McpGet = "mcp.get";
    public const string McpCheck = "mcp.check";
    public const string McpSet = "mcp.set";
    public const string McpApply = "mcp.apply";
    public const string McpRemove = "mcp.remove";

    // Vertrag 0007
    public const string SessionClearGate = "session.clearGate";

    // Vertrag 0008
    public const string HarnessDescribe = "harness.describe";
    public const string HarnessForget = "harness.forget";
    public const string HarnessSetEnabled = "harness.setEnabled";
    public const string HarnessSetWay = "harness.setWay";
    public const string HarnessCheck = "harness.check";
    public const string HarnessPlan = "harness.plan";
    public const string HarnessRun = "harness.run";
    public const string HarnessChanged = "harness.changed";
    public const string HarnessRemoved = "harness.removed";

    public const string SessionChanged = "session.changed";
    public const string SessionRemoved = "session.removed";
    public const string HubNotice = "hub.notice";
    public const string ProjectChanged = "project.changed";
    public const string ProjectRemoved = "project.removed";
    public const string SourceChanged = "source.changed";
    public const string SourceRemoved = "source.removed";

    /// <summary>Der Stand des Schlüsselspeichers hat sich geändert (Vertrag 0009); trägt den Stand, nie einen Wert.</summary>
    public const string SecretsChanged = "secrets.changed";
    public const string ProfileChanged = "profile.changed";
    public const string ProfileRemoved = "profile.removed";
    public const string UsageChanged = "usage.changed";
    public const string SkillsChanged = "skills.changed";
    public const string McpChanged = "mcp.changed";
}

/// <summary>Fehlercodes aus Vertrag 0002.</summary>
public static class ErrorCodes
{
    public const int ParseError = -32700;
    public const int InvalidRequest = -32600;
    public const int MethodNotFound = -32601;
    public const int InvalidParams = -32602;
    public const int InternalError = -32603;

    public const int ProtocolMismatch = -32001;
    public const int UnknownSession = -32002;
    public const int ProfileNotStartable = -32003;
    public const int FolderMissing = -32004;
    public const int StateForbids = -32005;
    public const int LaunchFailed = -32006;

    // Vertrag 0004
    public const int UnknownProject = -32007;
    public const int NoGit = -32008;
    public const int WorktreeFailed = -32009;

    /// <summary>Profil unbekannt oder ungültig (data.field, data.reason), eingebaut oder in Benutzung.</summary>
    public const int ProfileInvalid = -32010;

    /// <summary>Quelle unbekannt, ungültig (data.field) oder von einem Profil benutzt.</summary>
    public const int SourceInvalid = -32011;

    /// <summary>Quelle lässt sich nicht starten oder stoppen (data.reason).</summary>
    public const int SourceControl = -32012;

    // Vertrag 0006
    /// <summary>Quelle oder Ziel haben sich seit dem gezeigten Bericht geändert; nichts wurde geschrieben.</summary>
    public const int PlanStale = -32013;

    /// <summary>Eine Angabe zum Abgleich taugt nicht (data.field, data.reason).</summary>
    public const int SyncInvalid = -32014;

    /// <summary>Der Abgleich ließ sich nicht ausführen.</summary>
    public const int SyncFailed = -32015;

    // Vertrag 0008
    /// <summary>Beschreibung oder Angabe zu einer CLI ungültig (data.field, data.reason).</summary>
    public const int HarnessInvalid = -32016;

    /// <summary>Gesperrt, solange etwas dagegen steht, etwa laufende Sitzungen der CLI (data.reason).</summary>
    public const int HarnessBlocked = -32017;

    /// <summary>
    /// Der Plan ist veraltet: der Dienst würde jetzt eine andere Befehlszeile ausführen als die gezeigte
    /// (data.reason). Der Client lässt sich den Plan neu zeigen.
    /// </summary>
    public const int MaintenancePlanStale = -32018;

    // Vertrag 0009
    /// <summary>
    /// Der Schlüsselspeicher lehnt ab (data.kind, siehe <see cref="SecretErrorKinds"/>). Die Meldung nennt nie
    /// einen Schlüssel und nie ein Passwort.
    /// </summary>
    public const int SecretStore = -32019;

    // Vertrag 0004, N54
    /// <summary>
    /// git hat einem Worktree-Befehl in der Frist nicht geantwortet. Anders als <see cref="NoGit"/> sagt das
    /// nichts über den Ordner; geändert hat der Befehl nichts.
    /// </summary>
    public const int GitUnanswered = -32020;
}

/// <summary>Warum der Schlüsselspeicher ablehnt: <c>data.kind</c> am Fehler -32019 (Vertrag 0009, N7).</summary>
public static class SecretErrorKinds
{
    /// <summary>Es gibt noch keinen Speicher: erst ein Passwort setzen.</summary>
    public const string None = "none";

    /// <summary>Der Speicher ist zu: erst aufschließen.</summary>
    public const string Locked = "locked";

    public const string WrongPassword = "wrongPassword";

    /// <summary>Nach zu vielen falschen Passwörtern ist der nächste Versuch noch nicht dran.</summary>
    public const string Wait = "wait";

    /// <summary>Das neue Passwort hat nicht die verlangte Form.</summary>
    public const string InvalidPassword = "invalidPassword";

    /// <summary>Zum Ändern des Passworts fehlt das bisherige.</summary>
    public const string CurrentRequired = "currentRequired";

    /// <summary>Zum Leeren fehlt die Bestätigung.</summary>
    public const string Unconfirmed = "unconfirmed";

    /// <summary>Auf diesem System gibt es den Speicher nicht, oder seine Ablage ist beschädigt.</summary>
    public const string Unavailable = "unavailable";
}

[JsonConverter(typeof(JsonStringEnumConverter<StopMode>))]
public enum StopMode
{
    [JsonStringEnumMemberName("graceful")]
    Graceful,

    [JsonStringEnumMemberName("kill")]
    Kill,
}

[JsonConverter(typeof(JsonStringEnumConverter<NoticeLevel>))]
public enum NoticeLevel
{
    [JsonStringEnumMemberName("info")]
    Info,

    [JsonStringEnumMemberName("warn")]
    Warn,

    [JsonStringEnumMemberName("error")]
    Error,
}

public sealed record HelloParams(string Client, int Protocol);

public sealed record HelloResult(string Version, int Protocol, int Pid, DateTimeOffset StartedAt);

/// <summary>Antwort auf hub.shutdown: so viele Sitzungen enden mit dem Dienst.</summary>
public sealed record ShutdownResult(int Sessions);

public sealed record SessionListParams(bool? IncludeEnded = null);

public sealed record SessionIdParams(string SessionId);

/// <param name="Cwd">Darf leer sein, wenn ein Projekt oder ein Worktree den Ordner bestimmt (Vertrag 0004).</param>
public sealed record SessionCreateParams(
    string ProfileId,
    string Cwd,
    int Cols,
    int Rows,
    string? Title = null,
    string? ProjectId = null,
    WorktreeChoice? Worktree = null);

/// <summary>
/// Der Worktree für eine neue Sitzung (Vertrag 0004): mit <see cref="Path"/> ein vorhandener des Projekts,
/// sonst wird einer angelegt, benannt nach <see cref="Name"/> und ausgehend von <see cref="Base"/>.
/// </summary>
public sealed record WorktreeChoice(string? Name = null, string? Base = null, string? Path = null);

public sealed record ProjectIdParams(string ProjectId);

public sealed record ProjectAddParams(string Path, string? Name = null);

/// <param name="WorktreeRoot">Fehlt: unverändert. Leer: zurück zur Vorgabe neben dem Projekt.</param>
public sealed record ProjectUpdateParams(string ProjectId, string? Name = null, string? WorktreeRoot = null);

public sealed record WorktreeCreateParams(string ProjectId, string? Name = null, string? Base = null);

public sealed record WorktreeRemoveParams(string ProjectId, string Path, bool? Force = null);

public sealed record ProjectRemovedNotice(string ProjectId);

/// <summary>Fehlerdaten zu -32009: die Meldung von git oder die Dateien mit ungesicherten Änderungen.</summary>
public sealed record WorktreeErrorData(string? Detail = null, IReadOnlyList<string>? Files = null);

public sealed record SourceIdParams(string SourceId);

/// <param name="SourceId">Fehlt: alle Quellen neu fragen.</param>
public sealed record SourceRefreshParams(string? SourceId = null);

/// <param name="Program">Fehlt: der Hub kann die Quelle nicht starten, nur anzeigen.</param>
/// <param name="BasePath">Nur bei <c>compatible</c>; fehlt: <c>/v1</c> (Vertrag 0008, Teil C).</param>
/// <param name="KeyVariable">Nur bei <c>compatible</c>: der Name der Variable mit dem Schlüssel; fehlt: ohne Schlüssel.</param>
/// <param name="Apis">Nur bei <c>compatible</c>, dort Pflicht: was die Quelle spricht.</param>
/// <param name="ToolCalls">Nur bei <c>compatible</c>; fehlt: true.</param>
public sealed record SourceAddParams(
    string Kind,
    string Name,
    string Endpoint,
    string? Program = null,
    IReadOnlyList<string>? Arguments = null,
    string? BasePath = null,
    string? KeyVariable = null,
    IReadOnlyList<string>? Apis = null,
    bool? ToolCalls = null);

/// <param name="Program">Fehlt: unverändert. Leer: kein Programm mehr.</param>
/// <param name="BasePath">Fehlt: unverändert.</param>
/// <param name="KeyVariable">Fehlt: unverändert. Leer: ohne Schlüssel.</param>
/// <param name="Apis">Fehlt: unverändert.</param>
/// <param name="ToolCalls">Fehlt: unverändert.</param>
public sealed record SourceUpdateParams(
    string SourceId,
    string? Name = null,
    string? Endpoint = null,
    string? Program = null,
    IReadOnlyList<string>? Arguments = null,
    string? BasePath = null,
    string? KeyVariable = null,
    IReadOnlyList<string>? Apis = null,
    bool? ToolCalls = null);

public sealed record SourceRemovedNotice(string SourceId);

/// <summary>Der Schlüssel einer Quelle für den Schlüsselspeicher (Vertrag 0009). Der Dienst protokolliert ihn nie.</summary>
public sealed record SourceSetKeyParams(string SourceId, string Key);

/// <summary>Setzt das Passwort des Schlüsselspeichers oder ändert es.</summary>
/// <param name="Current">Das bisherige Passwort; Pflicht, sobald es einen Speicher gibt.</param>
public sealed record SecretsSetPasswordParams(string Password, string? Current = null);

public sealed record SecretsUnlockParams(string Password);

/// <param name="Confirm">Muss true sein: Leeren löscht alle gespeicherten Schlüssel und das Passwort.</param>
public sealed record SecretsResetParams(bool Confirm);

/// <summary><c>data</c> am Fehler -32019.</summary>
/// <param name="Kind">Einer der Namen aus <see cref="SecretErrorKinds"/>.</param>
public sealed record SecretErrorData(string Kind);

/// <summary>Fehlerdaten zu -32011: das Feld, das nicht taugt.</summary>
public sealed record FieldData(string Field);

public sealed record ProfileIdParams(string ProfileId);

/// <param name="SourceId">Fehlt: die CLI läuft mit ihrem eigenen Abo.</param>
/// <param name="Model">Fehlt: die CLI wählt. Pflicht mit <paramref name="SourceId"/>.</param>
/// <param name="Environment">null als Wert entfernt die Variable aus der Umgebung der Sitzung.</param>
public sealed record ProfileCreateParams(
    string Name,
    string HarnessId,
    string? SourceId = null,
    string? Model = null,
    IReadOnlyList<string>? Arguments = null,
    IReadOnlyDictionary<string, string?>? Environment = null);

/// <summary>Was fehlt, bleibt unverändert.</summary>
/// <param name="SourceId">Leer: keine Quelle mehr.</param>
/// <param name="Model">Leer: kein Modell mehr.</param>
public sealed record ProfileUpdateParams(
    string ProfileId,
    string? Name = null,
    string? HarnessId = null,
    string? SourceId = null,
    string? Model = null,
    IReadOnlyList<string>? Arguments = null,
    IReadOnlyDictionary<string, string?>? Environment = null);

public sealed record ProfileRemovedNotice(string ProfileId);

/// <summary>Fehlerdaten zu -32010: das Feld, das nicht taugt (null: das Profil als Ganzes), und warum.</summary>
public sealed record ProfileErrorData(string? Field, string Reason);

/// <param name="HarnessId">Fehlt: alle CLIs neu lesen.</param>
public sealed record UsageRefreshParams(string? HarnessId = null);

/// <param name="PlanId">Die Prüfsumme des Berichts, den der Nutzer gesehen hat; sie ist die Freigabe.</param>
/// <param name="Only">Nur diese Skills; fehlt: alle des Plans.</param>
/// <param name="Force">Im Ziel von Hand geänderte Skills, die überschrieben oder entfernt werden dürfen.</param>
public sealed record SkillsApplyParams(string PlanId, IReadOnlyList<string>? Only = null, IReadOnlyList<string>? Force = null);

public sealed record SkillsExcludeParams(string Name, bool Excluded);

/// <param name="HarnessId">Nur diese CLI neu fragen; fehlt: alle.</param>
public sealed record McpCheckParams(string? HarnessId = null);

/// <param name="Replace">Ein Eintrag gleichen Namens mit anderer Adresse darf ersetzt werden.</param>
/// <param name="Command">
/// Die Befehlszeile, die der Bericht als <c>command</c> gezeigt hat (Vertrag 0006, Regel 19). Der Dienst führt
/// nur sie aus; würde er inzwischen eine andere ausführen, meldet er -32013.
/// </param>
public sealed record McpApplyParams(string HarnessId, bool? Replace = null, IReadOnlyList<string>? Command = null);

/// <param name="Name">Der Name des Eintrags, den die Rückfrage gezeigt hat. Ohne ihn entfernt der Dienst nichts.</param>
/// <param name="Url">Seine Adresse, wie der Bericht sie in <c>target</c> genannt hat.</param>
public sealed record McpRemoveParams(string HarnessId, string? Name = null, string? Url = null);

/// <summary>Fehlerdaten zu -32014: das Feld, das nicht taugt, und warum.</summary>
public sealed record SyncErrorData(string? Field, string Reason);

/// <param name="Description">Der Inhalt der Datei, die eine CLI beschreibt (Vertrag 0008, Teil A).</param>
public sealed record HarnessDescribeParams(string Description);

public sealed record HarnessIdParams(string HarnessId);

/// <param name="Enabled">false: die CLI abschalten (Vertrag 0008, Regel 14). Auf der Platte ändert das nichts.</param>
public sealed record HarnessSetEnabledParams(string HarnessId, bool Enabled);

/// <param name="Way">Der Weg, auf dem die CLI installiert ist (Vertrag 0008, Regel 10); null nimmt die Angabe zurück.</param>
public sealed record HarnessSetWayParams(string HarnessId, string? Way);

/// <param name="Way">Fehlt: der Hub wählt den Weg (Vertrag 0008, Regel 8 und N2).</param>
public sealed record HarnessPlanParams(string HarnessId, MaintenanceAction Action, string? Way = null);

/// <summary>Die Freigabe eines Plans: genau eine CLI, eine Aktion und die Befehlszeile, die der Plan gezeigt hat.</summary>
public sealed record HarnessRunParams(
    string HarnessId, MaintenanceAction Action, string Way, IReadOnlyList<string> Command, int Cols, int Rows);

public sealed record HarnessRemovedNotice(string HarnessId);

/// <summary>Fehlerdaten zu -32016: das Feld, das nicht taugt, und warum.</summary>
public sealed record HarnessErrorData(string? Field, string Reason);

public sealed record SessionAttachParams(string SessionId, int Cols, int Rows);

public sealed record SessionAttachResult(string DataPipe, int ReplayBytes);

public sealed record SessionResizeParams(string SessionId, int Cols, int Rows);

public sealed record SessionSendTextParams(string SessionId, string Text, bool Submit);

public sealed record SessionStopParams(string SessionId, StopMode Mode);

public sealed record SessionResumeParams(string SessionId, int Cols, int Rows);

public sealed record SignalReportParams(string SessionId, string Token, string Event, JsonElement? Payload = null);

/// <summary>Nimmt die Sperre eines Gates von einer Sitzung (Vertrag 0007); am Gate ändert das nichts.</summary>
public sealed record SessionClearGateParams(string SessionId, string Gate);

public sealed record SessionRemovedNotice(string SessionId);

public sealed record HubNotice(NoticeLevel Level, string Text, string? SessionId = null);

public sealed record Empty;

/// <summary>Fehlerdaten zu -32001.</summary>
public sealed record MismatchData(int Client, int Server);

/// <summary>Fehlerdaten zu -32003.</summary>
public sealed record ReasonData(string Reason);

/// <summary>Fehlerdaten zu -32006.</summary>
public sealed record DetailData(string Detail);

/// <summary>Eine Zeile auf dem Steuerkanal: Aufruf, Antwort oder Mitteilung (JSON-RPC 2.0).</summary>
public sealed record RpcEnvelope
{
    [JsonPropertyName("jsonrpc")]
    public string JsonRpc { get; init; } = "2.0";

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? Id { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Method { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonElement? Params { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonElement? Result { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RpcError? Error { get; init; }
}

public sealed record RpcError(int Code, string Message)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonElement? Data { get; init; }
}

/// <summary>Der eine Ort, an dem das Protokoll zu JSON wird. Ohne Reflexion, also AOT-fest.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(RpcEnvelope))]
[JsonSerializable(typeof(JsonElement))]
[JsonSerializable(typeof(Session))]
[JsonSerializable(typeof(IReadOnlyList<Session>))]
[JsonSerializable(typeof(IReadOnlyList<Harness>))]
[JsonSerializable(typeof(IReadOnlyList<Profile>))]
[JsonSerializable(typeof(HelloParams))]
[JsonSerializable(typeof(HelloResult))]
[JsonSerializable(typeof(ShutdownResult))]
[JsonSerializable(typeof(SessionListParams))]
[JsonSerializable(typeof(SessionIdParams))]
[JsonSerializable(typeof(SessionCreateParams))]
[JsonSerializable(typeof(SessionAttachParams))]
[JsonSerializable(typeof(SessionAttachResult))]
[JsonSerializable(typeof(SessionResizeParams))]
[JsonSerializable(typeof(SessionSendTextParams))]
[JsonSerializable(typeof(SessionStopParams))]
[JsonSerializable(typeof(SessionResumeParams))]
[JsonSerializable(typeof(SignalReportParams))]
[JsonSerializable(typeof(SessionClearGateParams))]
[JsonSerializable(typeof(SessionRemovedNotice))]
[JsonSerializable(typeof(HubNotice))]
[JsonSerializable(typeof(Empty))]
[JsonSerializable(typeof(MismatchData))]
[JsonSerializable(typeof(ReasonData))]
[JsonSerializable(typeof(DetailData))]
[JsonSerializable(typeof(Project))]
[JsonSerializable(typeof(IReadOnlyList<Project>))]
[JsonSerializable(typeof(Worktree))]
[JsonSerializable(typeof(IReadOnlyList<Worktree>))]
[JsonSerializable(typeof(ProjectIdParams))]
[JsonSerializable(typeof(ProjectAddParams))]
[JsonSerializable(typeof(ProjectUpdateParams))]
[JsonSerializable(typeof(WorktreeCreateParams))]
[JsonSerializable(typeof(WorktreeRemoveParams))]
[JsonSerializable(typeof(ProjectRemovedNotice))]
[JsonSerializable(typeof(WorktreeErrorData))]
[JsonSerializable(typeof(ModelSource))]
[JsonSerializable(typeof(IReadOnlyList<ModelSource>))]
[JsonSerializable(typeof(SourceIdParams))]
[JsonSerializable(typeof(SourceRefreshParams))]
[JsonSerializable(typeof(SourceAddParams))]
[JsonSerializable(typeof(SourceUpdateParams))]
[JsonSerializable(typeof(SourceRemovedNotice))]
[JsonSerializable(typeof(SourceSetKeyParams))]
[JsonSerializable(typeof(SecretsSetPasswordParams))]
[JsonSerializable(typeof(SecretsUnlockParams))]
[JsonSerializable(typeof(SecretsResetParams))]
[JsonSerializable(typeof(SecretErrorData))]
[JsonSerializable(typeof(SecretStoreStatus))]
[JsonSerializable(typeof(FieldData))]
[JsonSerializable(typeof(Profile))]
[JsonSerializable(typeof(ProfileIdParams))]
[JsonSerializable(typeof(ProfileCreateParams))]
[JsonSerializable(typeof(ProfileUpdateParams))]
[JsonSerializable(typeof(ProfileRemovedNotice))]
[JsonSerializable(typeof(ProfileErrorData))]
[JsonSerializable(typeof(UsageReport))]
[JsonSerializable(typeof(IReadOnlyList<UsageReport>))]
[JsonSerializable(typeof(UsageRefreshParams))]
[JsonSerializable(typeof(SkillReport))]
[JsonSerializable(typeof(SkillManifest))]
[JsonSerializable(typeof(SkillsApplyParams))]
[JsonSerializable(typeof(SkillsExcludeParams))]
[JsonSerializable(typeof(SyncErrorData))]
[JsonSerializable(typeof(McpReport))]
[JsonSerializable(typeof(McpTarget))]
[JsonSerializable(typeof(IReadOnlyList<McpSeen>))]
[JsonSerializable(typeof(McpCheckParams))]
[JsonSerializable(typeof(McpApplyParams))]
[JsonSerializable(typeof(McpRemoveParams))]
[JsonSerializable(typeof(Harness))]
[JsonSerializable(typeof(HarnessDescribeParams))]
[JsonSerializable(typeof(HarnessIdParams))]
[JsonSerializable(typeof(HarnessSetEnabledParams))]
[JsonSerializable(typeof(HarnessRemovedNotice))]
[JsonSerializable(typeof(HarnessErrorData))]
[JsonSerializable(typeof(HarnessSetWayParams))]
[JsonSerializable(typeof(HarnessPlanParams))]
[JsonSerializable(typeof(HarnessRunParams))]
[JsonSerializable(typeof(MaintenancePlan))]
public sealed partial class ProtocolJson : JsonSerializerContext;
