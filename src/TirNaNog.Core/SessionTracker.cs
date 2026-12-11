namespace TirNaNog.Core;

/// <summary>
/// Ein Zustandswechsel, wie ihn ein Adapter oder der Dienst meldet. Fehlt <paramref name="State"/>, bleibt
/// der Zustand, wie er ist, und nur die Kennung der CLI wird gemerkt (Vertrag 0003, B2).
/// </summary>
public sealed record StateChange(SessionState? State, string? Detail = null, string? HarnessSessionId = null);

/// <summary>Was aus einer Meldung geworden ist.</summary>
public enum ApplyResult
{
    /// <summary>Der Zustand hat gewechselt.</summary>
    Changed,

    /// <summary>Gleicher Zustand, aber Detail, Quelle oder Kennung der CLI sind neu.</summary>
    Refreshed,

    /// <summary>Nichts hat sich geändert.</summary>
    Unchanged,

    /// <summary>Eine höhere Quelle hat in den letzten 30 Sekunden gesprochen.</summary>
    Superseded,

    /// <summary>Der Übergang ist im Automaten nicht erlaubt.</summary>
    Rejected,
}

/// <summary>
/// Hält den Zustand einer Sitzung und wendet Meldungen nach den Regeln aus Vertrag 0003 an:
/// erlaubte Übergänge, Vorrang der Quellen, Aufmerksamkeit. Nicht threadsicher; der Aufrufer sperrt.
/// </summary>
public sealed class SessionTracker
{
    /// <summary>So lange überschreibt eine niedrigere Quelle eine höhere nicht.</summary>
    public static readonly TimeSpan SourceHold = TimeSpan.FromSeconds(30);

    private DateTimeOffset _sourceAt;

    /// <summary>
    /// Ein Hinweis von außerhalb des Zustands (<see cref="CallAttention"/>). Er übersteht Zustandswechsel, bis
    /// der Nutzer hinsieht: nach einer Abweisung schreibt die CLI immer etwas, und der Wechsel dabei nähme
    /// den Hinweis sonst sofort wieder weg.
    /// </summary>
    private bool _called;

    public SessionTracker(DateTimeOffset now)
    {
        State = SessionState.Starting;
        Source = StateSource.Process;
        StateSince = now;
        _sourceAt = now;
    }

    public SessionState State { get; private set; }

    public StateSource Source { get; private set; }

    public DateTimeOffset StateSince { get; private set; }

    public string? Detail { get; private set; }

    public bool Attention { get; private set; }

    public string? HarnessSessionId { get; private set; }

    public ApplyResult Apply(StateChange change, StateSource source, DateTimeOffset now)
    {
        if (StateMachine.IsFinal(State))
        {
            return ApplyResult.Rejected;
        }

        // Ohne Zustand ist die Meldung nur eine Kennung; die nimmt jede Quelle zu jeder Zeit an.
        if (change.State is not { } target)
        {
            return NoteHarnessSession(change.HarnessSessionId) ? ApplyResult.Refreshed : ApplyResult.Unchanged;
        }

        // Der Prozess gilt immer sofort; sonst hält eine höhere Quelle 30 Sekunden lang vor.
        if (source != StateSource.Process && source < Source && now - _sourceAt < SourceHold)
        {
            return ApplyResult.Superseded;
        }

        // Regel 8: "fertig" endet nicht dadurch, dass die CLI danach "ruhig" meldet. Es bleibt stehen, bis
        // der Nutzer hinsieht (MarkSeen) oder neue Arbeit beginnt.
        if (State == SessionState.Done && target == SessionState.Idle)
        {
            return NoteHarnessSession(change.HarnessSessionId) ? ApplyResult.Refreshed : ApplyResult.Unchanged;
        }

        if (target == State)
        {
            // Eine Meldung ohne Detail löscht keines: zwei Wege können denselben Zustand melden, und der
            // genauere soll stehen bleiben.
            var refreshed = false;
            if (change.Detail is not null && change.Detail != Detail)
            {
                Detail = change.Detail;
                refreshed = true;
            }

            if (NoteHarnessSession(change.HarnessSessionId))
            {
                refreshed = true;
            }

            if (source != Source)
            {
                Source = source;
                refreshed = true;
            }

            _sourceAt = now;
            return refreshed ? ApplyResult.Refreshed : ApplyResult.Unchanged;
        }

        if (!StateMachine.CanTransition(State, target))
        {
            return ApplyResult.Rejected;
        }

        State = target;
        StateSince = now;
        Detail = change.Detail;
        Source = source;
        _sourceAt = now;
        Attention = _called || StateMachine.NeedsAttention(State);
        NoteHarnessSession(change.HarnessSessionId);
        return ApplyResult.Changed;
    }

    /// <summary>Merkt die Kennung der CLI. Liefert true, wenn sie neu ist.</summary>
    private bool NoteHarnessSession(string? id)
    {
        if (string.IsNullOrEmpty(id) || id == HarnessSessionId)
        {
            return false;
        }

        HarnessSessionId = id;
        return true;
    }

    /// <summary>
    /// Etwas außerhalb des Zustands verlangt den Nutzer, etwa ein Gate, das abgewiesen hat (Vertrag 0007,
    /// Regel 6). Liefert true, wenn sich dadurch etwas geändert hat.
    /// </summary>
    public bool CallAttention()
    {
        _called = true;
        if (Attention)
        {
            return false;
        }

        Attention = true;
        return true;
    }

    /// <summary>Der Nutzer hat die Sitzung angesehen. Liefert true, wenn sich dadurch etwas geändert hat.</summary>
    public bool MarkSeen(DateTimeOffset now)
    {
        _called = false;
        if (!Attention)
        {
            return false;
        }

        Attention = false;
        if (State == SessionState.Done)
        {
            State = SessionState.Idle;
            StateSince = now;
            Detail = null;
        }

        return true;
    }
}
