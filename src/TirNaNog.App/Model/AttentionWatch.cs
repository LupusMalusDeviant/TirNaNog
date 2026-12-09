using TirNaNog.Core;

namespace TirNaNog.App.Model;

/// <summary>
/// Der Hinweis außerhalb des Fensters (Vertrag 0003, B6 und E3): wie viele Sitzungen auf den Nutzer warten,
/// und ob seit dem letzten Blick eine dazugekommen ist. Gehört dem Fenster und wird nur von dessen Thread
/// benutzt.
/// </summary>
public sealed class AttentionWatch
{
    public const string AppTitle = "Tír na nÓg";

    private HashSet<string> _waiting = new(StringComparer.Ordinal);

    /// <summary>Sitzungen mit <c>attention</c>: blockiert oder fertig, und noch nicht angesehen.</summary>
    public int Count => _waiting.Count;

    /// <summary>
    /// Nimmt den neuen Stand. Liefert true, wenn eine Sitzung wartet, die beim letzten Mal noch nicht
    /// wartete – nur dann soll die Taskleiste blinken, nicht bei jeder Mitteilung aufs Neue.
    /// </summary>
    public bool Observe(IEnumerable<Session> sessions)
    {
        var now = new HashSet<string>(sessions.Where(s => s.Attention).Select(s => s.Id), StringComparer.Ordinal);
        var added = !now.IsSubsetOf(_waiting);
        _waiting = now;
        return added;
    }

    /// <summary>Der Fenstertitel: die Zahl steht vorn, damit sie auch in einer schmalen Taskleiste zu sehen ist.</summary>
    public static string WindowTitle(int waiting) => waiting <= 0 ? AppTitle : $"({waiting}) {AppTitle}";
}
