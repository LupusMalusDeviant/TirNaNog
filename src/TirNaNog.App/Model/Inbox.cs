using TirNaNog.Core;

namespace TirNaNog.App.Model;

/// <summary>Die Abteilungen des Posteingangs, in der Reihenfolge, in der sie im Fenster stehen.</summary>
public enum InboxGroup
{
    NeedsYou,
    Running,
    Resting,
    Ended,
}

/// <summary>
/// Der Posteingang links im Fenster (gewähltes Layout „Leitstand"): die Sitzungen nach Dringlichkeit, nicht
/// nach Alter. Oben steht, was auf den Nutzer wartet.
/// </summary>
public static class Inbox
{
    public static InboxGroup GroupOf(Session session) => session.State switch
    {
        SessionState.Exited or SessionState.Failed => InboxGroup.Ended,

        // Eine Freigabe wartet auf den Nutzer, auch wenn er sie schon gesehen hat.
        SessionState.Blocked => InboxGroup.NeedsYou,
        _ when session.Attention => InboxGroup.NeedsYou,
        SessionState.Starting or SessionState.Working => InboxGroup.Running,
        _ => InboxGroup.Resting,
    };

    public static string Title(InboxGroup group) => group switch
    {
        InboxGroup.NeedsYou => "Braucht dich",
        InboxGroup.Running => "Läuft",
        InboxGroup.Resting => "Ruht",
        _ => "Beendet",
    };

    /// <summary>
    /// Die Reihenfolge im Posteingang. Wer am längsten wartet, steht ganz oben; laufende und ruhende
    /// Sitzungen behalten ihren Platz, damit die Liste nicht springt; zuletzt Beendetes steht vor Älterem.
    /// </summary>
    public static IReadOnlyList<Session> Order(IEnumerable<Session> sessions) =>
    [
        .. sessions
            .OrderBy(GroupOf)
            .ThenBy(s => GroupOf(s) switch
            {
                InboxGroup.NeedsYou => s.StateSince.UtcTicks,
                InboxGroup.Ended => -(s.EndedAt ?? s.StateSince).UtcTicks,
                _ => 0,
            })
            .ThenBy(s => s.Id, StringComparer.Ordinal),
    ];
}
