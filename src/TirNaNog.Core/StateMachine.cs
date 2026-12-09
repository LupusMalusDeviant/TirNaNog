namespace TirNaNog.Core;

/// <summary>Die erlaubten Übergänge aus Vertrag 0003. Alles andere wird verworfen.</summary>
public static class StateMachine
{
    public static bool IsFinal(SessionState state) => state is SessionState.Exited or SessionState.Failed;

    /// <summary>In diesen Zuständen verlangt die Sitzung den Nutzer, bis er sie angesehen hat.</summary>
    public static bool NeedsAttention(SessionState state) => state is SessionState.Blocked or SessionState.Done;

    public static bool CanTransition(SessionState from, SessionState to)
    {
        if (IsFinal(from) || from == to)
        {
            return false;
        }

        if (IsFinal(to))
        {
            return true;
        }

        return (from, to) switch
        {
            (SessionState.Starting, SessionState.Idle or SessionState.Working or SessionState.Blocked) => true,
            (SessionState.Idle, SessionState.Working or SessionState.Blocked) => true,
            (SessionState.Working, SessionState.Blocked or SessionState.Done or SessionState.Idle) => true,
            (SessionState.Blocked, SessionState.Working or SessionState.Done or SessionState.Idle) => true,
            (SessionState.Done, SessionState.Idle or SessionState.Working or SessionState.Blocked) => true,
            _ => false,
        };
    }
}
