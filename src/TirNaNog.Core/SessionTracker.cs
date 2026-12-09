namespace TirNaNog.Core;

/// <summary>Ein Zustandswechsel, wie ihn ein Adapter oder der Dienst meldet.</summary>
public sealed record StateChange(SessionState State, string? Detail = null, string? HarnessSessionId = null);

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

        // Der Prozess gilt immer sofort; sonst hält eine höhere Quelle 30 Sekunden lang vor.
        if (source != StateSource.Process && source < Source && now - _sourceAt < SourceHold)
        {
            return ApplyResult.Superseded;
        }

        if (change.State == State)
        {
            var refreshed = false;
            if (change.Detail != Detail)
            {
                Detail = change.Detail;
                refreshed = true;
            }

            if (change.HarnessSessionId is not null && change.HarnessSessionId != HarnessSessionId)
            {
                HarnessSessionId = change.HarnessSessionId;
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

        if (!StateMachine.CanTransition(State, change.State))
        {
            return ApplyResult.Rejected;
        }

        State = change.State;
        StateSince = now;
        Detail = change.Detail;
        Source = source;
        _sourceAt = now;
        Attention = StateMachine.NeedsAttention(State);
        if (change.HarnessSessionId is not null)
        {
            HarnessSessionId = change.HarnessSessionId;
        }

        return ApplyResult.Changed;
    }

    /// <summary>Der Nutzer hat die Sitzung angesehen. Liefert true, wenn sich dadurch etwas geändert hat.</summary>
    public bool MarkSeen(DateTimeOffset now)
    {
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
