using TirNaNog.Core;

namespace TirNaNog.App.Model;

/// <summary>
/// Was die Oberfläche über die Sitzungen weiß: der Stand aus session.list, fortgeschrieben mit jeder
/// Mitteilung des Dienstes. Gehört dem Fenster und wird nur von dessen Thread benutzt.
/// </summary>
public sealed class SessionBoard
{
    private readonly Dictionary<string, Session> _sessions = new(StringComparer.Ordinal);

    public int Count => _sessions.Count;

    /// <summary>Die Sitzungen in der Reihenfolge des Posteingangs.</summary>
    public IReadOnlyList<Session> Ordered() => Inbox.Order(_sessions.Values);

    public Session? Find(string? sessionId) =>
        sessionId is not null && _sessions.TryGetValue(sessionId, out var session) ? session : null;

    /// <summary>Der Stand aus session.list ersetzt alles Bisherige.</summary>
    public void Replace(IEnumerable<Session> sessions)
    {
        _sessions.Clear();
        foreach (var session in sessions)
        {
            _sessions[session.Id] = session;
        }
    }

    /// <summary>session.changed: neu oder geändert.</summary>
    public void Apply(Session session) => _sessions[session.Id] = session;

    /// <summary>session.removed.</summary>
    public void Remove(string sessionId) => _sessions.Remove(sessionId);

    /// <summary>
    /// Welche Sitzung nach einer Änderung gezeigt werden soll: die bisherige, solange es sie gibt; sonst die
    /// dringendste.
    /// </summary>
    public string? Selection(string? current)
    {
        if (Find(current) is not null)
        {
            return current;
        }

        var ordered = Ordered();
        return ordered.Count > 0 ? ordered[0].Id : null;
    }
}
