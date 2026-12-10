using TirNaNog.Core;

namespace TirNaNog.App.Model;

/// <summary>Welche Skills die Tabelle zeigt.</summary>
public enum SkillFilter
{
    All,

    /// <summary>Was ein freigegebener Plan schriebe: kopieren, erneuern, entfernen.</summary>
    ToWrite,

    /// <summary>Wo der Hub nicht mitschreibt.</summary>
    Conflicts,

    Excluded,
}

/// <summary>Der Ton der Marke eines Zustands; so heißen auch die Farben im Thema (<c>Pill.&lt;Ton&gt;</c>).</summary>
public enum SkillTone
{
    Working,
    Blocked,
    Done,
    Idle,
    Failed,
}

/// <summary>Eine Zeile der Tabelle.</summary>
/// <param name="Note">Hinweise in Worten oder, wenn es eines gibt, das Problem; sonst „–".</param>
/// <param name="CanForce">Im Ziel von Hand geändert: lässt sich nach Rückfrage überschreiben.</param>
/// <param name="CanExclude">Lässt sich ausnehmen oder, wenn <paramref name="Excluded"/>, wieder aufnehmen.</param>
public sealed record SkillLine(
    string Name,
    string State,
    SkillTone Tone,
    string Action,
    string Note,
    bool NoteIsProblem,
    bool CanForce,
    bool CanExclude,
    bool Excluded)
{
    /// <summary>Wie ein Vorleseprogramm die Zeile nennt.</summary>
    public string Spoken => Action == "-" ? $"{Name}, {State}, {Note}" : $"{Name}, {State}, Aktion {Action}, {Note}";
}

/// <summary>Ein Filter über der Tabelle mit seiner Zahl, etwa „Konflikte 2".</summary>
public sealed record SkillChip(SkillFilter Filter, string Text);

/// <summary>Eine Rückfrage vor dem Schreiben und der Aufruf, der bei Ja folgt (Vertrag 0006, Regel 7).</summary>
public sealed record SkillAsk(
    string Title, string Text, string PlanId, IReadOnlyList<string>? Only = null, IReadOnlyList<string>? Force = null);

/// <summary>
/// Was die Ansicht „Abgleich" von den Skills zeigt (gewählte Variante A): eine Tabelle, Filter darüber, der
/// Plan darunter. Ohne Oberfläche und ohne Dienst, damit es sich prüfen lässt.
/// </summary>
public sealed class SyncBoard
{
    /// <summary>Der Bericht, wie der Dienst ihn zuletzt gegeben hat; null, solange keiner da ist.</summary>
    public SkillReport? Report { get; private set; }

    /// <summary>Es gibt einen Plan, nichts spricht gegen das Schreiben, und er schriebe etwas.</summary>
    public bool CanWrite => Report is { Problem: null } && Steps().Count > 0;

    public void Replace(SkillReport? report) => Report = report;

    public void Clear() => Report = null;

    public IReadOnlyList<SkillChip> Chips() =>
    [
        new(SkillFilter.All, $"Alle {Count(SkillFilter.All)}"),
        new(SkillFilter.ToWrite, $"Zu schreiben {Count(SkillFilter.ToWrite)}"),
        new(SkillFilter.Conflicts, $"Konflikte {Count(SkillFilter.Conflicts)}"),
        new(SkillFilter.Excluded, $"Ausgenommen {Count(SkillFilter.Excluded)}"),
    ];

    public IReadOnlyList<SkillLine> Lines(SkillFilter filter) =>
        [.. Entries().Where(entry => Shows(filter, entry)).Select(Line)];

    /// <summary>Die Auswahl bleibt, solange ihre Zeile zu sehen ist; sonst gilt die erste.</summary>
    public string? Selection(string? name, SkillFilter filter)
    {
        var lines = Lines(filter);
        return lines.Any(line => line.Name == name) ? name : lines.Count == 0 ? null : lines[0].Name;
    }

    /// <summary>Die Zeile unter der Tabelle: was ein „Schreiben" täte und was liegen bleibt.</summary>
    public string PlanText()
    {
        if (Report is null)
        {
            return "Noch kein Stand.";
        }

        if (Report.Problem is not null)
        {
            return "Geschrieben wird nicht, solange das oben nicht behoben ist.";
        }

        var steps = Steps();
        var conflicts = Count(SkillFilter.Conflicts);
        var left = conflicts switch
        {
            0 => string.Empty,
            1 => " · 1 Konflikt bleibt liegen",
            _ => $" · {conflicts} Konflikte bleiben liegen",
        };
        return steps.Count == 0 ? $"Nichts zu schreiben{left}" : $"Plan: {Parts(steps)}{left}";
    }

    /// <summary>Woher und wohin, in einer Zeile.</summary>
    public string Where() => Report is null ? string.Empty : $"Quelle {Report.Source}  →  Ziel {Report.Target}";

    /// <summary>Welche CLI woraus liest.</summary>
    public string Readers()
    {
        if (Report is null)
        {
            return string.Empty;
        }

        return $"Aus der Quelle liest: {Names(SkillReads.Source)} · Aus dem Ziel liest: {Names(SkillReads.Target)}";
    }

    /// <summary>Die Rückfrage vor dem Schreiben des ganzen Plans; null, wenn es nichts zu schreiben gibt.</summary>
    public SkillAsk? AskWrite()
    {
        if (!CanWrite || Report is not { } report)
        {
            return null;
        }

        var steps = Steps();
        var lines = new List<string>();
        foreach (var (action, label) in new[]
        {
            (SkillAction.Copy, "Kopieren"),
            (SkillAction.Update, "Erneuern"),
            (SkillAction.Remove, "Entfernen"),
        })
        {
            var names = steps.Where(entry => entry.Action == action).Select(entry => entry.Name).ToList();
            if (names.Count > 0)
            {
                lines.Add($"{label}: {string.Join(", ", names)}");
            }
        }

        var count = steps.Count == 1 ? "1 Skill" : $"{steps.Count} Skills";
        return new SkillAsk(
            "Skills schreiben",
            $"{count} nach {report.Target} schreiben?\n\n{string.Join("\n", lines)}\n\n"
            + "Der Hub fasst dort nur an, was er selbst gelegt hat. In die Quelle schreibt er nie.",
            report.PlanId);
    }

    /// <summary>Die Rückfrage vor dem Überschreiben eines von Hand geänderten Skills; null, wenn er das nicht ist.</summary>
    public SkillAsk? AskForce(string name)
    {
        if (Report is not { Problem: null } report
            || report.Entries.FirstOrDefault(entry => entry.Name == name) is not { State: SkillState.Touched })
        {
            return null;
        }

        return new SkillAsk(
            "Skill überschreiben",
            $"„{name}“ in {report.Target} überschreiben?\n\n"
            + "Was dort von Hand geändert wurde, geht verloren: der Hub legt den Stand der Quelle darüber. "
            + "Gibt es den Skill in der Quelle nicht mehr oder ist er ausgenommen, entfernt er ihn.",
            report.PlanId,
            Only: [name],
            Force: [name]);
    }

    private static bool Shows(SkillFilter filter, SkillEntry entry) => filter switch
    {
        SkillFilter.ToWrite => entry.Action is SkillAction.Copy or SkillAction.Update or SkillAction.Remove,
        SkillFilter.Conflicts => entry.Action == SkillAction.Conflict,
        SkillFilter.Excluded => IsExcluded(entry),
        _ => true,
    };

    private static SkillLine Line(SkillEntry entry) => new(
        entry.Name,
        SkillRules.Label(entry.State),
        entry.State switch
        {
            SkillState.Same => SkillTone.Done,
            SkillState.Missing or SkillState.Changed or SkillState.Orphan => SkillTone.Working,
            SkillState.Touched or SkillState.Foreign => SkillTone.Blocked,
            SkillState.Invalid => SkillTone.Failed,
            _ => SkillTone.Idle,
        },
        SkillRules.Label(entry.Action),
        entry.Problem ?? Note(entry),
        entry.Problem is not null,
        CanForce: entry.State == SkillState.Touched,

        // Was der Hub nie anfasst (fremd, untauglich) oder was es in der Quelle nicht mehr gibt, braucht keine Ausnahme.
        // Ein ausgenommener Skill lässt sich immer zurückholen, auch solange er noch im Ziel liegt.
        CanExclude: IsExcluded(entry) || entry.State is SkillState.Missing or SkillState.Same or SkillState.Changed,
        Excluded: IsExcluded(entry));

    private static bool IsExcluded(SkillEntry entry) => entry.Excluded || entry.State == SkillState.Excluded;

    /// <summary>Die Hinweise in Worten. Liegt ein ausgenommener Skill noch im Ziel, steht das davor: es erklärt seinen Stand.</summary>
    private static string Note(SkillEntry entry)
    {
        var hints = entry.Hints.Select(SkillRules.Label);
        if (entry.Excluded && entry.State != SkillState.Excluded)
        {
            hints = hints.Prepend("ausgenommen, liegt noch im Ziel");
        }

        var note = string.Join(", ", hints);
        return note.Length == 0 ? "–" : note;
    }

    private static string Parts(List<SkillEntry> steps)
    {
        var parts = new List<string>();
        foreach (var (action, verb) in new[]
        {
            (SkillAction.Copy, "kopieren"),
            (SkillAction.Update, "erneuern"),
            (SkillAction.Remove, "entfernen"),
        })
        {
            if (steps.Count(entry => entry.Action == action) is > 0 and var count)
            {
                parts.Add($"{count} {verb}");
            }
        }

        return string.Join(", ", parts);
    }

    private IReadOnlyList<SkillEntry> Entries() => Report?.Entries ?? [];

    private int Count(SkillFilter filter) => Entries().Count(entry => Shows(filter, entry));

    private List<SkillEntry> Steps() => [.. Entries().Where(entry => Shows(SkillFilter.ToWrite, entry))];

    private string Names(SkillReads side)
    {
        var names = Report!.Readers
            .Where(reader => reader.Reads == side || reader.Reads == SkillReads.Both)
            .Select(reader => reader.HarnessId)
            .ToList();
        return names.Count == 0 ? "–" : string.Join(", ", names);
    }
}
