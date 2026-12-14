using System.IO.Pipes;
using System.Text.Json;
using TirNaNog.Core;

namespace TirNaNog.Protocol;

/// <summary>
/// Die Pipe ließ sich öffnen, aber auf <c>hub.hello</c> kam in der Frist keine Antwort: jemand hält die
/// Pipe – ein Dienst, der hängt oder noch startet, oder ein fremdes Programm unter demselben Namen. Das ist
/// etwas anderes als „kein Dienst da": einen weiteren zu starten hilft nicht.
/// </summary>
public sealed class HubNotAnsweringException : TimeoutException
{
    public HubNotAnsweringException()
        : this("Die Pipe ist belegt, aber dort antwortet kein Dienst.")
    {
    }

    public HubNotAnsweringException(string message)
        : base(message)
    {
    }

    public HubNotAnsweringException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// Client des Dienstes: verbindet sich, meldet sich mit hub.hello an und bietet jede Methode aus
/// Vertrag 0002 als Aufruf. Oberfläche und Befehlszeile benutzen nur diese Klasse.
/// </summary>
public sealed class HubClient : IAsyncDisposable
{
    private readonly RpcConnection _connection;
    private readonly Task _reader;

    private HubClient(RpcConnection connection, Task reader, HelloResult hub)
    {
        _connection = connection;
        _reader = reader;
        Hub = hub;
    }

    /// <summary>Was der Dienst bei der Anmeldung über sich gesagt hat.</summary>
    public HelloResult Hub { get; }

    /// <summary>Wird ausgelöst, sobald die Verbindung endet.</summary>
    public CancellationToken Closed => _connection.Closed;

    /// <summary>
    /// Verbindet und meldet an. Ist kein Dienst da, endet der Versuch nach <paramref name="timeout"/> mit
    /// <see cref="TimeoutException"/>; passt die Fassung nicht, mit <see cref="RpcException"/> -32001.
    /// Dieselbe Frist gilt danach für die Antwort auf <c>hub.hello</c>: bleibt sie aus, endet der Versuch
    /// mit <see cref="HubNotAnsweringException"/> (Vertrag 0002, Nachtrag vom 2026-12-13). Ebenso, wenn es die
    /// Pipe gibt, aber keine ihrer Instanzen in der Frist frei wird (Nachtrag vom 2026-12-14).
    /// </summary>
    public static Task<HubClient> ConnectAsync(
        string pipeName,
        string clientName,
        TimeSpan timeout,
        Action<string, JsonElement?>? onNotification,
        CancellationToken cancellationToken) =>
        ConnectAsync(pipeName, clientName, timeout, timeout, onNotification, cancellationToken);

    /// <summary>
    /// Wie oben, mit einer eigenen Frist für die Antwort auf <c>hub.hello</c>: <paramref name="timeout"/>
    /// sagt, wie lange die Pipe zum Öffnen haben darf, <paramref name="answerTimeout"/>, wie lange danach
    /// der Dienst für seine Antwort – und wie lange insgesamt eine Pipe, die es gibt, für eine freie Instanz.
    /// </summary>
    public static async Task<HubClient> ConnectAsync(
        string pipeName,
        string clientName,
        TimeSpan timeout,
        TimeSpan answerTimeout,
        Action<string, JsonElement?>? onNotification,
        CancellationToken cancellationToken)
    {
        var pipe = await LocalPipeClient
            .ConnectAsync(pipeName, timeout, answerTimeout, cancellationToken).ConfigureAwait(false);
        var connection = new RpcConnection(pipe, handler: null, onNotification);
        var reader = Task.Run(() => connection.RunAsync(CancellationToken.None), CancellationToken.None);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(answerTimeout);
        try
        {
            var hub = await connection.CallAsync(
                Methods.HubHello,
                new HelloParams(clientName, ProtocolVersion.Current),
                ProtocolJson.Default.HelloParams,
                ProtocolJson.Default.HelloResult,
                limit.Token).ConfigureAwait(false);
            return new HubClient(connection, reader, hub);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Nicht der Aufrufer hat abgebrochen, die Frist ist abgelaufen.
            await connection.DisposeAsync().ConfigureAwait(false);
            throw new HubNotAnsweringException();
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Beendet den Dienst und mit ihm alle seine Sitzungen (Vertrag 0002, hub.shutdown).</summary>
    public Task<ShutdownResult> ShutdownAsync(CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.HubShutdown, new Empty(), ProtocolJson.Default.Empty,
            ProtocolJson.Default.ShutdownResult, cancellationToken);

    public Task<IReadOnlyList<Harness>> ListHarnessesAsync(CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.HarnessList, new Empty(), ProtocolJson.Default.Empty,
            ProtocolJson.Default.IReadOnlyListHarness, cancellationToken);

    /// <summary>Nimmt die Beschreibung einer CLI auf oder ersetzt die eigene dieser Kennung (Vertrag 0008).</summary>
    public Task<Harness> DescribeHarnessAsync(string description, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.HarnessDescribe, new HarnessDescribeParams(description), ProtocolJson.Default.HarnessDescribeParams,
            ProtocolJson.Default.Harness, cancellationToken);

    /// <summary>Nimmt die eigene Beschreibung einer CLI aus der Ablage; das Programm bleibt.</summary>
    public Task ForgetHarnessAsync(string harnessId, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.HarnessForget, new HarnessIdParams(harnessId), ProtocolJson.Default.HarnessIdParams,
            ProtocolJson.Default.Empty, cancellationToken);

    /// <summary>Schaltet eine CLI ab oder wieder an; auf der Platte ändert das nichts.</summary>
    public Task<Harness> SetHarnessEnabledAsync(string harnessId, bool enabled, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.HarnessSetEnabled, new HarnessSetEnabledParams(harnessId, enabled), ProtocolJson.Default.HarnessSetEnabledParams,
            ProtocolJson.Default.Harness, cancellationToken);

    /// <summary>Nennt den Weg, auf dem eine CLI installiert ist; null nimmt die Angabe zurück.</summary>
    public Task<Harness> SetHarnessWayAsync(string harnessId, string? way, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.HarnessSetWay, new HarnessSetWayParams(harnessId, way), ProtocolJson.Default.HarnessSetWayParams,
            ProtocolJson.Default.Harness, cancellationToken);

    /// <summary>Fragt den Paketverwalter nach der neuesten Fassung einer CLI; der Dienst merkt sie sich.</summary>
    public Task<Harness> CheckHarnessAsync(string harnessId, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.HarnessCheck, new HarnessIdParams(harnessId), ProtocolJson.Default.HarnessIdParams,
            ProtocolJson.Default.Harness, cancellationToken);

    /// <summary>Zeigt, was der Hub zum Installieren, Aktualisieren oder Entfernen ausführen würde; führt nichts aus.</summary>
    public Task<MaintenancePlan> PlanHarnessAsync(HarnessPlanParams parameters, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.HarnessPlan, parameters, ProtocolJson.Default.HarnessPlanParams,
            ProtocolJson.Default.MaintenancePlan, cancellationToken);

    /// <summary>Gibt einen Plan frei: der Dienst startet seine Befehlszeile als sichtbare Sitzung.</summary>
    public Task<Session> RunHarnessAsync(HarnessRunParams parameters, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.HarnessRun, parameters, ProtocolJson.Default.HarnessRunParams,
            ProtocolJson.Default.Session, cancellationToken);

    public Task<IReadOnlyList<Profile>> ListProfilesAsync(CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.ProfileList, new Empty(), ProtocolJson.Default.Empty,
            ProtocolJson.Default.IReadOnlyListProfile, cancellationToken);

    public Task<Profile> CreateProfileAsync(ProfileCreateParams parameters, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.ProfileCreate, parameters, ProtocolJson.Default.ProfileCreateParams,
            ProtocolJson.Default.Profile, cancellationToken);

    public Task<Profile> UpdateProfileAsync(ProfileUpdateParams parameters, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.ProfileUpdate, parameters, ProtocolJson.Default.ProfileUpdateParams,
            ProtocolJson.Default.Profile, cancellationToken);

    public Task RemoveProfileAsync(string profileId, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.ProfileRemove, new ProfileIdParams(profileId), ProtocolJson.Default.ProfileIdParams,
            ProtocolJson.Default.Empty, cancellationToken);

    public Task<IReadOnlyList<Session>> ListSessionsAsync(bool includeEnded, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.SessionList, new SessionListParams(includeEnded), ProtocolJson.Default.SessionListParams,
            ProtocolJson.Default.IReadOnlyListSession, cancellationToken);

    public Task<Session> GetSessionAsync(string sessionId, CancellationToken cancellationToken) =>
        SessionCallAsync(Methods.SessionGet, sessionId, cancellationToken);

    public Task<Session> CreateSessionAsync(SessionCreateParams parameters, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.SessionCreate, parameters, ProtocolJson.Default.SessionCreateParams,
            ProtocolJson.Default.Session, cancellationToken);

    public Task<SessionAttachResult> AttachAsync(string sessionId, int cols, int rows, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.SessionAttach, new SessionAttachParams(sessionId, cols, rows),
            ProtocolJson.Default.SessionAttachParams, ProtocolJson.Default.SessionAttachResult, cancellationToken);

    public Task DetachAsync(string sessionId, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.SessionDetach, new SessionIdParams(sessionId), ProtocolJson.Default.SessionIdParams,
            ProtocolJson.Default.Empty, cancellationToken);

    public Task ResizeAsync(string sessionId, int cols, int rows, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.SessionResize, new SessionResizeParams(sessionId, cols, rows),
            ProtocolJson.Default.SessionResizeParams, ProtocolJson.Default.Empty, cancellationToken);

    public Task SendTextAsync(string sessionId, string text, bool submit, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.SessionSendText, new SessionSendTextParams(sessionId, text, submit),
            ProtocolJson.Default.SessionSendTextParams, ProtocolJson.Default.Empty, cancellationToken);

    public Task<Session> MarkSeenAsync(string sessionId, CancellationToken cancellationToken) =>
        SessionCallAsync(Methods.SessionMarkSeen, sessionId, cancellationToken);

    public Task<Session> StopAsync(string sessionId, StopMode mode, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.SessionStop, new SessionStopParams(sessionId, mode), ProtocolJson.Default.SessionStopParams,
            ProtocolJson.Default.Session, cancellationToken);

    public Task<Session> ResumeAsync(string sessionId, int cols, int rows, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.SessionResume, new SessionResumeParams(sessionId, cols, rows),
            ProtocolJson.Default.SessionResumeParams, ProtocolJson.Default.Session, cancellationToken);

    public Task RemoveAsync(string sessionId, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.SessionRemove, new SessionIdParams(sessionId), ProtocolJson.Default.SessionIdParams,
            ProtocolJson.Default.Empty, cancellationToken);

    public Task<Session> ClearGateAsync(string sessionId, string gate, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.SessionClearGate, new SessionClearGateParams(sessionId, gate),
            ProtocolJson.Default.SessionClearGateParams, ProtocolJson.Default.Session, cancellationToken);

    public Task ReportSignalAsync(SignalReportParams parameters, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.SignalReport, parameters, ProtocolJson.Default.SignalReportParams,
            ProtocolJson.Default.Empty, cancellationToken);

    public Task<IReadOnlyList<Project>> ListProjectsAsync(CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.ProjectList, new Empty(), ProtocolJson.Default.Empty,
            ProtocolJson.Default.IReadOnlyListProject, cancellationToken);

    public Task<Project> AddProjectAsync(string path, string? name, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.ProjectAdd, new ProjectAddParams(path, name), ProtocolJson.Default.ProjectAddParams,
            ProtocolJson.Default.Project, cancellationToken);

    public Task<Project> UpdateProjectAsync(ProjectUpdateParams parameters, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.ProjectUpdate, parameters, ProtocolJson.Default.ProjectUpdateParams,
            ProtocolJson.Default.Project, cancellationToken);

    public Task RemoveProjectAsync(string projectId, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.ProjectRemove, new ProjectIdParams(projectId), ProtocolJson.Default.ProjectIdParams,
            ProtocolJson.Default.Empty, cancellationToken);

    public Task<IReadOnlyList<Worktree>> ListWorktreesAsync(string projectId, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.WorktreeList, new ProjectIdParams(projectId), ProtocolJson.Default.ProjectIdParams,
            ProtocolJson.Default.IReadOnlyListWorktree, cancellationToken);

    public Task<Worktree> CreateWorktreeAsync(WorktreeCreateParams parameters, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.WorktreeCreate, parameters, ProtocolJson.Default.WorktreeCreateParams,
            ProtocolJson.Default.Worktree, cancellationToken);

    public Task RemoveWorktreeAsync(WorktreeRemoveParams parameters, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.WorktreeRemove, parameters, ProtocolJson.Default.WorktreeRemoveParams,
            ProtocolJson.Default.Empty, cancellationToken);

    public Task<IReadOnlyList<ModelSource>> ListSourcesAsync(CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.SourceList, new Empty(), ProtocolJson.Default.Empty,
            ProtocolJson.Default.IReadOnlyListModelSource, cancellationToken);

    public Task<ModelSource> AddSourceAsync(SourceAddParams parameters, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.SourceAdd, parameters, ProtocolJson.Default.SourceAddParams,
            ProtocolJson.Default.ModelSource, cancellationToken);

    public Task<ModelSource> UpdateSourceAsync(SourceUpdateParams parameters, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.SourceUpdate, parameters, ProtocolJson.Default.SourceUpdateParams,
            ProtocolJson.Default.ModelSource, cancellationToken);

    public Task RemoveSourceAsync(string sourceId, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.SourceRemove, new SourceIdParams(sourceId), ProtocolJson.Default.SourceIdParams,
            ProtocolJson.Default.Empty, cancellationToken);

    /// <summary>Speichert den Schlüssel einer Quelle im Schlüsselspeicher (Vertrag 0009); zurück kommt die Quelle, nie der Wert.</summary>
    public Task<ModelSource> SetSourceKeyAsync(string sourceId, string key, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.SourceSetKey, new SourceSetKeyParams(sourceId, key), ProtocolJson.Default.SourceSetKeyParams,
            ProtocolJson.Default.ModelSource, cancellationToken);

    public Task<ModelSource> ClearSourceKeyAsync(string sourceId, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.SourceClearKey, new SourceIdParams(sourceId), ProtocolJson.Default.SourceIdParams,
            ProtocolJson.Default.ModelSource, cancellationToken);

    public Task<SecretStoreStatus> SecretsStatusAsync(CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.SecretsStatus, new Empty(), ProtocolJson.Default.Empty,
            ProtocolJson.Default.SecretStoreStatus, cancellationToken);

    /// <summary>Legt den Schlüsselspeicher an oder ändert sein Passwort; zum Ändern gehört das bisherige.</summary>
    public Task<SecretStoreStatus> SetSecretsPasswordAsync(string password, string? current, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.SecretsSetPassword, new SecretsSetPasswordParams(password, current), ProtocolJson.Default.SecretsSetPasswordParams,
            ProtocolJson.Default.SecretStoreStatus, cancellationToken);

    public Task<SecretStoreStatus> UnlockSecretsAsync(string password, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.SecretsUnlock, new SecretsUnlockParams(password), ProtocolJson.Default.SecretsUnlockParams,
            ProtocolJson.Default.SecretStoreStatus, cancellationToken);

    public Task<SecretStoreStatus> LockSecretsAsync(CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.SecretsLock, new Empty(), ProtocolJson.Default.Empty,
            ProtocolJson.Default.SecretStoreStatus, cancellationToken);

    /// <summary>Leert den Schlüsselspeicher: alle Schlüssel und das Passwort.</summary>
    public Task<SecretStoreStatus> ResetSecretsAsync(CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.SecretsReset, new SecretsResetParams(Confirm: true), ProtocolJson.Default.SecretsResetParams,
            ProtocolJson.Default.SecretStoreStatus, cancellationToken);

    /// <summary>Fragt eine Quelle sofort neu; ohne Kennung alle.</summary>
    public Task<IReadOnlyList<ModelSource>> RefreshSourcesAsync(string? sourceId, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.SourceRefresh, new SourceRefreshParams(sourceId), ProtocolJson.Default.SourceRefreshParams,
            ProtocolJson.Default.IReadOnlyListModelSource, cancellationToken);

    /// <summary>Der Stand der Abos, wie der Dienst ihn zuletzt gelesen hat (Vertrag 0005).</summary>
    public Task<IReadOnlyList<UsageReport>> ListUsageAsync(CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.UsageList, new Empty(), ProtocolJson.Default.Empty,
            ProtocolJson.Default.IReadOnlyListUsageReport, cancellationToken);

    /// <summary>Liest den Stand einer CLI neu, ohne Kennung den aller; eine Statuszeile lässt sich nicht anstoßen.</summary>
    public Task<IReadOnlyList<UsageReport>> RefreshUsageAsync(string? harnessId, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.UsageRefresh, new UsageRefreshParams(harnessId), ProtocolJson.Default.UsageRefreshParams,
            ProtocolJson.Default.IReadOnlyListUsageReport, cancellationToken);

    /// <summary>Wie die Skills zwischen Quelle und Ziel stehen (Vertrag 0006); der Dienst liest dafür beide Seiten neu.</summary>
    public Task<SkillReport> SkillsStatusAsync(CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.SkillsStatus, new Empty(), ProtocolJson.Default.Empty, ProtocolJson.Default.SkillReport, cancellationToken);

    /// <summary>Schreibt, was der Bericht mit dieser Prüfsumme gezeigt hat; passt sie nicht mehr, geschieht nichts.</summary>
    public Task<SkillReport> ApplySkillsAsync(
        string planId, IReadOnlyList<string>? only, IReadOnlyList<string>? force, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.SkillsApply, new SkillsApplyParams(planId, only, force), ProtocolJson.Default.SkillsApplyParams,
            ProtocolJson.Default.SkillReport, cancellationToken);

    public Task<SkillReport> ExcludeSkillAsync(string name, bool excluded, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.SkillsExclude, new SkillsExcludeParams(name, excluded), ProtocolJson.Default.SkillsExcludeParams,
            ProtocolJson.Default.SkillReport, cancellationToken);

    /// <summary>Der MCP-Eintrag und sein zuletzt gelesener Stand je CLI (Vertrag 0006); fragt keine CLI.</summary>
    public Task<McpReport> McpAsync(CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.McpGet, new Empty(), ProtocolJson.Default.Empty, ProtocolJson.Default.McpReport, cancellationToken);

    /// <summary>Fragt die CLIs neu, alle oder eine.</summary>
    public Task<McpReport> CheckMcpAsync(string? harnessId, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.McpCheck, new McpCheckParams(harnessId), ProtocolJson.Default.McpCheckParams,
            ProtocolJson.Default.McpReport, cancellationToken);

    /// <summary>Legt den Eintrag fest; fasst keine CLI an.</summary>
    public Task<McpReport> SetMcpAsync(McpTarget target, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.McpSet, target, ProtocolJson.Default.McpTarget, ProtocolJson.Default.McpReport, cancellationToken);

    /// <summary>
    /// Die Freigabe für eine CLI: der Dienst führt die Befehlszeile aus, die der Bericht gezeigt hat, und nur sie.
    /// </summary>
    /// <param name="command">Die Befehlszeile aus <see cref="McpEntry.Command"/>, wie die Rückfrage sie gezeigt hat.</param>
    public Task<McpReport> ApplyMcpAsync(
        string harnessId, IReadOnlyList<string>? command, bool replace, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.McpApply, new McpApplyParams(harnessId, replace ? true : null, command), ProtocolJson.Default.McpApplyParams,
            ProtocolJson.Default.McpReport, cancellationToken);

    /// <param name="shown">Der Eintrag, den die Rückfrage gezeigt hat; ohne ihn entfernt der Dienst nichts.</param>
    public Task<McpReport> RemoveMcpAsync(string harnessId, McpTarget? shown, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.McpRemove, new McpRemoveParams(harnessId, shown?.Name, shown?.Url), ProtocolJson.Default.McpRemoveParams,
            ProtocolJson.Default.McpReport, cancellationToken);

    public Task<ModelSource> StartSourceAsync(string sourceId, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.SourceStart, new SourceIdParams(sourceId), ProtocolJson.Default.SourceIdParams,
            ProtocolJson.Default.ModelSource, cancellationToken);

    public Task<ModelSource> StopSourceAsync(string sourceId, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            Methods.SourceStop, new SourceIdParams(sourceId), ProtocolJson.Default.SourceIdParams,
            ProtocolJson.Default.ModelSource, cancellationToken);

    /// <summary>Roher Aufruf; für Tests und für Methoden späterer Stufen.</summary>
    public Task<JsonElement> CallAsync(string method, JsonElement? parameters, CancellationToken cancellationToken) =>
        _connection.CallAsync(method, parameters, cancellationToken);

    /// <summary>Öffnet den Datenkanal, dessen Namen session.attach geliefert hat.</summary>
    public static async Task<Stream> OpenDataPipeAsync(string dataPipe, TimeSpan timeout, CancellationToken cancellationToken) =>
        await LocalPipeClient.ConnectAsync(dataPipe, timeout, cancellationToken).ConfigureAwait(false);

    public async ValueTask DisposeAsync()
    {
        await _connection.DisposeAsync().ConfigureAwait(false);
        try
        {
            await _reader.ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException)
        {
            // Die Leseschleife endet mit der Verbindung; das ist hier kein Fehler.
        }
    }

    private Task<Session> SessionCallAsync(string method, string sessionId, CancellationToken cancellationToken) =>
        _connection.CallAsync(
            method, new SessionIdParams(sessionId), ProtocolJson.Default.SessionIdParams,
            ProtocolJson.Default.Session, cancellationToken);
}
