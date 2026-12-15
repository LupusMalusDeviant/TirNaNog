using TirNaNog.Core;
using TirNaNog.Protocol;

namespace TirNaNog.App.Model;

/// <summary>Was die Ansicht „Projekte" mit den Worktrees des gewählten Projekts als Nächstes tut.</summary>
public enum WorktreeStep
{
    /// <summary>Nichts: die Tabelle bleibt, wie sie ist.</summary>
    Keep,

    /// <summary>Neu laden; die Tabelle bleibt stehen, bis die Antwort da ist.</summary>
    Load,

    /// <summary>Neu laden, und die Tabelle beginnt leer: ein anderes Projekt, oder es ist noch nichts geladen.</summary>
    LoadEmpty,
}

/// <summary>
/// Entscheidet, wann die Ansicht „Projekte" die Worktrees des gewählten Projekts beim Dienst neu lädt, und
/// was unter „Worktrees" steht, wenn ein Laden scheitert (Vertrag 0004, N53 und N54 f und g). Ohne Fenster
/// und ohne Dienst, damit Tests jede Reihenfolge von Mitteilungen und Antworten durchspielen können.
/// <para>
/// Geladen wird, wenn sich am Projekt oder an seinen laufenden Sitzungen etwas geändert hat – nicht, weil git
/// schweigt oder wieder antwortet: eine Tabelle, die steht, bleibt stehen. Hat git dem Laden selbst nicht
/// geantwortet (<see cref="ErrorCodes.GitUnanswered"/>), und sagt das Projekt „ohne Antwort", wartet die Ansicht
/// auf die Mitteilung, dass es wieder antwortet, und fragt bis dahin nicht von sich aus.
/// </para>
/// </summary>
public sealed class WorktreeLoad
{
    private string? _stamp;
    private int _round;
    private bool _failed;
    private bool _waiting;
    private bool _silent;

    /// <summary>Was unter „Worktrees" steht, weil das letzte Laden gescheitert ist; sonst null.</summary>
    public string? Note { get; private set; }

    /// <summary>
    /// Wofür zuletzt geladen wurde: das Projekt, sein Git-Stand, sein Ort für Worktrees und seine laufenden
    /// Sitzungen. Ob git zuletzt geantwortet hat, gehört nicht dazu (N53).
    /// </summary>
    public static string Stamp(Project project, IEnumerable<Session> sessions)
    {
        var running = string.Join(',', sessions
            .Where(s => s.ProjectId == project.Id && !StateMachine.IsFinal(s.State))
            .Select(s => s.Id)
            .Order(StringComparer.Ordinal));
        return $"{project.Id}|{project.Git}|{project.WorktreeRoot}|{project.Sessions}|{running}";
    }

    /// <summary>
    /// Nichts gilt mehr als geladen: nach einer neuen Verbindung, nach dem Anlegen oder Entfernen eines
    /// Worktrees, und wenn das Projekt keine Worktrees hat. Ein Laden, das noch läuft, zählt nicht mehr.
    /// </summary>
    public void Forget()
    {
        _stamp = null;
        _round++;
        _failed = false;
        _waiting = false;
        Note = null;
    }

    /// <summary>Das gewählte Projekt, wie es jetzt ist: bei jeder Mitteilung und bei jedem Neuzeichnen.</summary>
    public WorktreeStep Seen(Project project, IEnumerable<Session> sessions)
    {
        var stamp = Stamp(project, sessions);
        if (_stamp is null || !_stamp.StartsWith(project.Id + "|", StringComparison.Ordinal))
        {
            // Ein anderes Projekt: dessen Tabelle beginnt leer und nicht mit den Zeilen des vorigen.
            Forget();
            _stamp = stamp;
            _silent = project.GitUnanswered;
            return WorktreeStep.LoadEmpty;
        }

        // Was das Projekt zuletzt gesagt hat. Gemerkt wird der Stand, nicht der Wechsel: das Fenster reicht
        // mehrere Mitteilungen am Stück herein, und zu sehen ist dann nur die letzte.
        _silent = project.GitUnanswered;

        if (_waiting)
        {
            if (project.GitUnanswered)
            {
                // Solange git schweigt, fragt die Ansicht nicht wieder, was auch sonst anders ist.
                return WorktreeStep.Keep;
            }

            _stamp = stamp;
            return WorktreeStep.Load;
        }

        // Nach einem anderen Fehler wird beim nächsten Anlass noch einmal geladen, auch bei gleichem Stand:
        // sonst bliebe die Tabelle leer (Plan 0006, Punkt 58).
        if (stamp == _stamp && !_failed)
        {
            return WorktreeStep.Keep;
        }

        _stamp = stamp;
        return WorktreeStep.Load;
    }

    /// <summary>Ein Laden beginnt. Die Nummer gehört zu seinem Ergebnis: nur das des letzten zählt.</summary>
    public int Begin()
    {
        _failed = false;
        _waiting = false;
        return ++_round;
    }

    /// <summary>Das Laden ist gelungen. false: es ist überholt, und sein Ergebnis wird nicht gezeigt.</summary>
    public bool Loaded(int round)
    {
        if (round != _round)
        {
            return false;
        }

        Note = null;
        return true;
    }

    /// <summary>Das Laden ist mit einem Fehler des Dienstes geendet.</summary>
    /// <param name="tableShown">Es steht schon eine Tabelle da; sie bleibt.</param>
    /// <returns>
    /// <see cref="WorktreeStep.Load"/>: gleich noch einmal laden – oder, ist die Ansicht verdeckt, es lassen;
    /// dann sagt <see cref="Seen"/> es beim nächsten Mal.
    /// </returns>
    public WorktreeStep Failed(int round, int code, string message, bool tableShown)
    {
        if (round != _round)
        {
            return WorktreeStep.Keep;
        }

        if (code != ErrorCodes.GitUnanswered)
        {
            _failed = true;
            Note = message;
            return WorktreeStep.Keep;
        }

        // Steht schon eine Tabelle da, sagt es der Hinweis im Kopf des Projekts (N53 g), und hier steht nichts.
        Note = tableShown ? null : ProjectText.WorktreesUnread;
        if (!_silent)
        {
            // Das Projekt sagt, git antworte: die Mitteilung, auf die zu warten wäre, ist schon gekommen –
            // während dieses Laden lief – oder sie kommt nie. Also gleich noch einmal; jeder Versuch dauert
            // beim Dienst so lange wie die Frist von git (N54 g). Lädt die Ansicht jetzt nicht, weil sie
            // verdeckt ist, bleibt das Laden gemerkt: der nächste Blick auf das Projekt holt es nach, sobald
            // das Projekt dann sagt, git antworte.
            _waiting = true;
            return WorktreeStep.Load;
        }

        _waiting = true;
        return WorktreeStep.Keep;
    }
}
