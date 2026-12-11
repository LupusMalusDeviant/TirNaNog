using TirNaNog.Adapters;
using TirNaNog.Core;
using TirNaNog.Pty;

namespace TirNaNog.Dienst;

/// <summary>Auf welchem Weg ein Signal ankam (Vertrag 0003, B1).</summary>
internal enum SignalWay
{
    /// <summary>Die CLI hat tirnanog signal aufgerufen.</summary>
    Hook,

    /// <summary>Die CLI hat eine Steuerfolge in ihre Ausgabe geschrieben.</summary>
    Stream,

    /// <summary>Der lokale Server der CLI hat ein Ereignis gemeldet.</summary>
    Feed,
}

/// <summary>
/// Eine laufende Sitzung im Dienst: Pseudo-Terminal, Puffer, Zustand und die angehängten Terminals.
/// Alles Veränderliche steht unter <see cref="Gate"/>.
/// </summary>
internal sealed class LiveSession
{
    private readonly Lock _inputGate = new();

    public LiveSession(
        string id,
        string title,
        Profile profile,
        IHarnessAdapter adapter,
        string? projectId,
        string cwd,
        string token,
        IPty pty,
        int cols,
        int rows,
        DateTimeOffset now)
    {
        Id = id;
        Title = title;
        Profile = profile;
        Adapter = adapter;
        ProjectId = projectId;
        Cwd = cwd;
        Token = token;
        Pty = pty;
        Cols = cols;
        Rows = rows;
        CreatedAt = now;
        LastActivityAt = now;
        LastOutputAt = now;
        Tracker = new SessionTracker(now);
    }

    public Lock Gate { get; } = new();

    public string Id { get; }

    public string Title { get; }

    public Profile Profile { get; }

    public IHarnessAdapter Adapter { get; }

    public string? ProjectId { get; set; }

    /// <summary>Der Worktree, in dem die Sitzung läuft; sonst null (Vertrag 0004).</summary>
    public string? Worktree { get; init; }

    public string Cwd { get; }

    /// <summary>Der Zufallswert, den nur diese Sitzung in ihrer Umgebung hat; er weist ihre Signale aus.</summary>
    public string Token { get; }

    public IPty Pty { get; }

    public OutputBuffer Buffer { get; } = new();

    public SessionTracker Tracker { get; }

    public List<DataChannel> Channels { get; } = [];

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset LastActivityAt { get; set; }

    public DateTimeOffset LastOutputAt { get; set; }

    /// <summary>Wann zuletzt eine Mitteilung zu dieser Sitzung hinausging; für die Grenze von einer je Sekunde.</summary>
    public DateTimeOffset LastNotifiedAt { get; set; }

    /// <summary>Es gibt Aktivität, die noch nicht mitgeteilt ist.</summary>
    public bool Dirty { get; set; }

    /// <summary>
    /// Die CLI hat auf einem Weg gesprochen, der alle Zustände meldet; ihre Ausgabe wird nicht mehr gedeutet.
    /// </summary>
    public bool SignalSeen { get; set; }

    /// <summary>Liest Signale aus der Ausgabe mit; null, wenn die CLI dort keine sendet.</summary>
    public IStreamSignals? StreamSignals { get; init; }

    /// <summary>Der Nutzer hat das Ende verlangt (session.stop).</summary>
    public bool StopRequested { get; set; }

    /// <summary>Der Dienst hört auf und beendet die Sitzung deshalb.</summary>
    public bool ServiceEnding { get; set; }

    public int Cols { get; set; }

    public int Rows { get; set; }

    public DateTimeOffset? EndedAt { get; set; }

    public int? ExitCode { get; set; }

    /// <summary>Wird erfüllt, sobald die Sitzung beendet und abgelegt ist.</summary>
    public TaskCompletionSource<Session> Ended { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Offene Sperren von Hausregeln, die neueste zuerst (Vertrag 0007). Nur unter <see cref="Gate"/> ändern.</summary>
    public IReadOnlyList<GateBlock> Gates { get; set; } = [];

    /// <summary>Unbekannte Signale, die für diese Sitzung schon einmal protokolliert wurden.</summary>
    public HashSet<string> LoggedEvents { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gesetzt, wenn in der Sitzung ein Verwaltungsbefehl läuft (Vertrag 0008, Regel 9). Sie hat dann kein
    /// Profil und keine Abrechnung: in ihr läuft kein Modell.
    /// </summary>
    public SessionMaintenance? Maintenance { get; init; }

    /// <summary>Der Stand als Protokoll-Datentyp. Nur unter <see cref="Gate"/> aufrufen.</summary>
    public Session Snapshot() => new(
        Id,
        Title,
        Profile.Id,
        Adapter.Id,
        ProjectId,
        Cwd,
        Tracker.State,
        Tracker.StateSince,
        Tracker.Detail,
        Tracker.Source,
        Tracker.Attention,
        EndedAt is null ? Pty.ProcessId : null,
        Tracker.HarnessSessionId,
        CreatedAt,
        LastActivityAt,
        EndedAt,
        ExitCode,
        Worktree,
        Maintenance is null ? Profile.Billing : null,
        Profile.SourceId,
        Profile.Model)
    {
        Gates = Gates,
        Maintenance = Maintenance,
    };

    /// <summary>Schreibt Eingabe in das Terminal; mehrere Schreiber kommen nacheinander dran.</summary>
    public Task WriteInputAsync(ReadOnlyMemory<byte> bytes)
    {
        // Der Eingabestrom des Pseudo-Terminals ist synchron; ein kurzer Riegel genügt.
        lock (_inputGate)
        {
            try
            {
                Pty.Input.Write(bytes.Span);
                Pty.Input.Flush();
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException or NotSupportedException)
            {
                // Das Programm ist beendet; die Eingabe hat keinen Empfänger mehr.
            }
        }

        return Task.CompletedTask;
    }
}
