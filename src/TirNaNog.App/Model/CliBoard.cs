using System.Globalization;
using TirNaNog.Core;

namespace TirNaNog.App.Model;

/// <summary>Eine Zeile in der Liste der CLIs.</summary>
/// <param name="Group">„Eingebaut", „Katalog" oder „Eigene".</param>
/// <param name="State">Das eine Wort vor der Zeile: „an", „aus", „Update", „nicht installiert", „ungültig".</param>
/// <param name="Line">Was hinter dem Wort steht, etwa Fassung und „aktuell"; leer, wenn es nichts gibt.</param>
public sealed record CliLine(string Id, string Name, string Group, string State, string Line, Tone Tone)
{
    /// <summary>Wie ein Vorleseprogramm die Zeile nennt.</summary>
    public string Spoken => Line.Length == 0 ? $"{Name}, {State}" : $"{Name}, {State}, {Line}";
}

/// <summary>Eine Marke im Kopf der Seite einer CLI.</summary>
/// <param name="Key">Der Schlüssel der Farben in Theme.xaml („Abo", „Lokal", „Netz"); null: eine neutrale Marke.</param>
public sealed record CliChip(string Text, string? Key = null);

/// <summary>Eine Zeile unter „Kann": eine Fähigkeit und was sie im Hub heißt.</summary>
public sealed record CanLine(string Name, string Text, bool Can)
{
    /// <summary>Wie ein Vorleseprogramm die Zeile nennt.</summary>
    public string Spoken => $"{Name}: {Text}";
}

/// <summary>Eine Zeile unter „Wege": ein Weg, sein Paket und ob der Hub darüber etwas ausführen kann.</summary>
/// <param name="Way">Die Kennung des Wegs, wie der Dienst sie nennt.</param>
/// <param name="Installed">Auf diesem Weg ist die CLI installiert.</param>
/// <param name="CanName">Der Nutzer kann dem Hub diesen Weg nennen (<c>harness.setWay</c>).</param>
/// <param name="CanInstall">Über diesen Weg lässt sich ein Plan zum Installieren holen.</param>
public sealed record WayLine(
    string Way, string Name, string Package, string Text, bool Available, bool Installed, bool CanName, bool CanInstall)
{
    /// <summary>Was der Knopf an der Zeile tut; null: sie hat keinen.</summary>
    public string? Action => CanInstall ? "Darüber installieren …" : CanName ? "Diesen Weg nennen" : null;

    public bool HasAction => Action is not null;

    /// <summary>Wie ein Vorleseprogramm die Zeile nennt.</summary>
    public string Spoken => Package.Length == 0 ? $"{Name}: {Text}" : $"{Name}, {Package}: {Text}";
}

/// <summary>Was sich an einer CLI gerade tun lässt, je mit dem Grund für das Gesperrte.</summary>
/// <param name="UpdateIsMain">Ein Update ist bekannt: „Aktualisieren" ist der Handgriff, um den es geht.</param>
public sealed record CliActions(
    bool CanInstall,
    bool CanUpdate,
    bool UpdateIsMain,
    bool CanRemove,
    bool CanCheck,
    string? CheckBlock,
    bool CanForget,
    bool CanSwitch);

/// <summary>Der Plan einer Aktion, wie die Karte ihn zeigt (Vertrag 0008, Regel 8).</summary>
/// <param name="Command">Die Befehlszeile zum Lesen; null, wenn der Hub nichts ausführt.</param>
/// <param name="Problem">Warum der Hub nichts ausführt, oder was der Nutzer selbst tut; sonst null.</param>
/// <param name="Hint">Was vor der Freigabe zu wissen ist; null, wenn es nichts gibt.</param>
public sealed record PlanView(
    string Title,
    string? Command,
    IReadOnlyList<FactLine> Facts,
    string? Problem,
    string? Hint,
    bool CanRun);

/// <summary>
/// Was die Oberfläche über die CLIs weiß: der Stand aus harness.list. Gehört dem Fenster und wird nur von
/// dessen Thread benutzt.
/// </summary>
public sealed class CliBoard
{
    private readonly List<Harness> _harnesses = [];

    public int Count => _harnesses.Count;

    /// <summary>Der Stand aus harness.list ersetzt alles Bisherige. Ein Terminal ohne CLI ist keine CLI und fehlt hier.</summary>
    public void Replace(IEnumerable<Harness> harnesses)
    {
        _harnesses.Clear();
        _harnesses.AddRange(harnesses.Where(harness => !ProfileText.Traits(harness.Id).Shell));
    }

    /// <summary>Eine einzelne Antwort des Dienstes (An- und Abschalten, Weg, Nachsehen) gilt sofort.</summary>
    public void Apply(Harness harness)
    {
        var at = _harnesses.FindIndex(known => known.Id == harness.Id);
        if (at >= 0)
        {
            _harnesses[at] = harness;
        }
        else if (!ProfileText.Traits(harness.Id).Shell)
        {
            _harnesses.Add(harness);
        }
    }

    public void Remove(string harnessId) => _harnesses.RemoveAll(known => known.Id == harnessId);

    public Harness? Find(string? harnessId) =>
        harnessId is null ? null : _harnesses.FirstOrDefault(known => known.Id == harnessId);

    /// <summary>
    /// Die CLIs in drei Gruppen: eingebaut, Katalog, eigene. Die eingebauten stehen, wie der Dienst sie nennt;
    /// die anderen nach Namen, damit eine neue nicht irgendwo landet.
    /// </summary>
    public IReadOnlyList<Harness> Ordered() =>
    [
        .. _harnesses.Where(h => h.Origin == HarnessOrigin.BuiltIn),
        .. _harnesses.Where(h => h.Origin == HarnessOrigin.Catalog).OrderBy(h => h.Name, StringComparer.CurrentCultureIgnoreCase),
        .. _harnesses.Where(h => h.Origin == HarnessOrigin.Own).OrderBy(h => h.Name, StringComparer.CurrentCultureIgnoreCase),
    ];

    /// <summary>Welche CLI nach einer Änderung gezeigt wird: die bisherige, solange es sie gibt; sonst die erste.</summary>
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

/// <summary>Wie die Oberfläche CLIs und ihre Verwaltung nennt. An einer Stelle, damit es überall gleich heißt.</summary>
public static class CliText
{
    public const string BuiltInGroup = "Eingebaut";

    public const string CatalogGroup = "Katalog";

    public const string OwnGroup = "Eigene";

    /// <summary>Was ohne Sitzung dasteht, wenn eine CLI nicht auf dem Rechner ist.</summary>
    public const string NotFound = "auf diesem Rechner nicht gefunden";

    public static string Group(HarnessOrigin origin) => origin switch
    {
        HarnessOrigin.BuiltIn => BuiltInGroup,
        HarnessOrigin.Catalog => CatalogGroup,
        _ => OwnGroup,
    };

    /// <summary>Die Herkunft als Marke: dieselben Wörter wie in der Befehlszeile.</summary>
    public static string Origin(HarnessOrigin origin) => origin switch
    {
        HarnessOrigin.BuiltIn => "eingebaut",
        HarnessOrigin.Catalog => "Katalog",
        _ => "eigen",
    };

    /// <summary>Ein Weg, wie man ihn sagt; ein unbekannter heißt „unbekannt".</summary>
    public static string Way(string? way) => way switch
    {
        null or "" => "unbekannt",
        MaintenanceWays.Own => "eigener Befehl",
        _ => way,
    };

    public static string Action(MaintenanceAction action) => action switch
    {
        MaintenanceAction.Install => "Installieren",
        MaintenanceAction.Update => "Aktualisieren",
        _ => "Entfernen",
    };

    /// <summary>true: der Paketverwalter nennt eine andere Fassung als die installierte.</summary>
    public static bool HasUpdate(Harness harness) =>
        harness.Installed && harness.Latest is { Length: > 0 } latest && harness.Version is { Length: > 0 } version && latest != version;

    /// <summary>true: nachgesehen, und die installierte Fassung ist die neueste.</summary>
    public static bool IsCurrent(Harness harness) =>
        harness.Installed && harness.Latest is { Length: > 0 } latest && latest == harness.Version;

    /// <summary>Die Zeile der Liste: ein Wort mit Farbe, dahinter Fassung und Stand.</summary>
    public static CliLine Line(Harness harness)
    {
        var group = Group(harness.Origin);
        if (harness.Problem is not null)
        {
            return new CliLine(harness.Id, harness.Name, group, "ungültig", "Beschreibung wird nicht benutzt", Tone.Failed);
        }

        if (!harness.Enabled)
        {
            // Eine abgeschaltete CLI sucht der Hub nicht; eine Fassung nennt er nur, wenn er sie noch kennt.
            return new CliLine(harness.Id, harness.Name, group, "aus", harness.Version ?? string.Empty, Tone.Idle);
        }

        if (!harness.Installed)
        {
            return new CliLine(harness.Id, harness.Name, group, "nicht installiert", string.Empty, Tone.Idle);
        }

        var version = harness.Version ?? "Fassung unbekannt";
        return HasUpdate(harness)
            ? new CliLine(harness.Id, harness.Name, group, $"Update {harness.Latest}", version, Tone.Blocked)
            : new CliLine(harness.Id, harness.Name, group, "an", IsCurrent(harness) ? $"{version} · aktuell" : version, Tone.Done);
    }

    /// <summary>Wie viele CLIs es sind und wie viele ein Update haben, etwa „7 · 1 Update".</summary>
    public static string Count(IReadOnlyList<Harness> harnesses)
    {
        var updates = harnesses.Count(HasUpdate);
        var count = harnesses.Count.ToString(CultureInfo.InvariantCulture);
        return updates switch
        {
            0 => count,
            1 => $"{count} · 1 Update",
            _ => string.Create(CultureInfo.InvariantCulture, $"{count} · {updates} Updates"),
        };
    }

    /// <summary>Die Zeile unter dem Namen: wo das Programm liegt.</summary>
    public static string Path(Harness harness) =>
        !string.IsNullOrWhiteSpace(harness.Path) ? harness.Path
        : !harness.Enabled ? "abgeschaltet: der Hub sucht sie nicht"
        : NotFound;

    /// <summary>
    /// Die Marken im Kopf: Herkunft, Fassung, Stand der Fassung, Weg und worüber eine Sitzung ohne Quelle
    /// läuft. Eine beschriebene CLI meldet sich selbst an; ob dahinter ein Abo steht, sieht der Hub nicht
    /// (Vertrag 0008, Regel 5 und N13).
    /// </summary>
    public static IReadOnlyList<CliChip> Chips(Harness harness)
    {
        var chips = new List<CliChip> { new(Origin(harness.Origin)) };
        if (harness.Problem is not null)
        {
            chips.Add(new CliChip("Beschreibung ungültig", "Netz"));
            return chips;
        }

        if (!harness.Enabled)
        {
            chips.Add(new CliChip("abgeschaltet"));
        }
        else if (!harness.Installed)
        {
            chips.Add(new CliChip("nicht installiert"));
        }

        if (harness.Version is { Length: > 0 } version)
        {
            chips.Add(new CliChip($"Fassung {version}"));
        }

        if (HasUpdate(harness))
        {
            chips.Add(new CliChip($"neu: {harness.Latest}", "Netz"));
        }
        else if (IsCurrent(harness))
        {
            chips.Add(new CliChip("aktuell", "Lokal"));
        }

        if (harness.Installed)
        {
            chips.Add(new CliChip($"Weg: {Way(harness.Way)}"));
        }

        chips.Add(harness.Origin == HarnessOrigin.BuiltIn ? new CliChip("Abo", "Abo") : new CliChip("eigene Anmeldung", "Netz"));
        return chips;
    }

    /// <summary>Was sich tun lässt. Ob eine Aktion dann auch geht, sagt erst der Plan des Dienstes.</summary>
    public static CliActions Actions(Harness harness)
    {
        var usable = harness.Problem is null;
        var asks = harness.Installed && harness.Way is MaintenanceWays.Npm or MaintenanceWays.Winget;
        var checkBlock = !usable ? "Die Beschreibung ist ungültig; der Hub benutzt sie nicht."
            : !harness.Enabled ? "Eine abgeschaltete CLI fragt der Hub nicht."
            : !harness.Installed ? "Nachsehen geht erst, wenn die CLI installiert ist."
            : !asks ? "Für diesen Weg gibt es keine Auskunft: „Aktualisieren“ sagt selbst, ob es etwas gab."
            : null;
        return new CliActions(
            // Abgeschaltet sucht der Dienst die CLI nicht und lehnt jeden Plan ab: kein Knopf, der nur absagt.
            CanInstall: usable && harness.Enabled && !harness.Installed,
            CanUpdate: usable && harness.Installed,
            UpdateIsMain: HasUpdate(harness),
            CanRemove: usable && harness.Installed,
            CanCheck: checkBlock is null,
            CheckBlock: checkBlock,
            CanForget: harness.Origin == HarnessOrigin.Own,
            CanSwitch: usable);
    }

    /// <summary>
    /// Der Satz unter den Knöpfen: was Abschalten heißt, warum eine Beschreibung nicht benutzt wird, was ein
    /// Lauf gerade geändert hat (Regel 18) und wann zuletzt nach Updates gesehen wurde.
    /// </summary>
    /// <param name="before">Die Fassung vor dem letzten Aktualisieren aus dieser Ansicht; null: keines.</param>
    public static string Why(Harness harness, string? before, DateTimeOffset now)
    {
        var parts = new List<string>();
        if (harness.Problem is { } problem)
        {
            parts.Add($"Der Hub benutzt diese Beschreibung nicht: {problem}");
            return string.Join(' ', parts);
        }

        if (!harness.Enabled)
        {
            parts.Add("Abgeschaltet: der Hub sucht und fragt sie nicht, ihre Profile starten nicht. Auf der Platte ändert das nichts; laufende Sitzungen laufen weiter.");
        }

        if (before is not null && harness.Version is { Length: > 0 } version && version != before)
        {
            parts.Add($"Aktualisiert von {before} auf {version}.");
        }
        else if (before is not null && harness.Installed)
        {
            parts.Add($"Nach dem Aktualisieren ist die Fassung dieselbe: {before}.");
        }

        if (harness.Installed && harness.Enabled)
        {
            parts.Add(Checked(harness, now));
        }

        return string.Join(' ', parts);
    }

    /// <summary>Wann der Hub zuletzt nach einer neueren Fassung gesehen hat. Von selbst tut er es nie (Regel 17).</summary>
    public static string Checked(Harness harness, DateTimeOffset now)
    {
        if (harness.LatestCheckedAt is not { } at)
        {
            return "Nach Updates noch nicht gesehen; der Hub tut es nur auf deinen Wunsch.";
        }

        var elapsed = now - at;
        return elapsed < TimeSpan.FromMinutes(1)
            ? "Nach Updates gesehen gerade eben."
            : $"Nach Updates gesehen vor {Labels.Elapsed(elapsed)}.";
    }

    /// <summary>Die fünf Fähigkeiten einer CLI, je mit dem, was der Hub damit tut oder ohne sie nicht kann.</summary>
    public static IReadOnlyList<CanLine> Can(Harness harness)
    {
        var can = harness.Capabilities;
        return
        [
            new CanLine("Signale", can.Signals ? "meldet dem Hub ihren Zustand selbst" : "der Hub deutet den Zustand aus der Ausgabe", can.Signals),
            new CanLine("Fortsetzen", can.Resume ? "eine beendete Sitzung lässt sich fortsetzen" : "eine beendete Sitzung bleibt beendet", can.Resume),
            new CanLine("Verbrauch", can.Usage ? "steht im Kopf des Fensters" : "nennt sie dem Hub nicht", can.Usage),
            new CanLine("Skills", can.Skills ? "liest die gemeinsamen Skills" : "kein Ziel des Skill-Abgleichs", can.Skills),
            new CanLine("MCP", can.Mcp ? "der Hub kann seinen MCP-Eintrag bei ihr pflegen" : "der Hub trägt bei ihr keinen MCP-Server ein", can.Mcp),
        ];
    }

    /// <summary>
    /// Die Wege der CLI. Nennen lässt sich ein Weg über einen Paketverwalter, solange der Hub den Weg einer
    /// installierten CLI nicht kennt oder der Nutzer ihn genannt hat (Regel 10).
    /// </summary>
    public static IReadOnlyList<WayLine> Ways(Harness harness) =>
    [
        .. harness.Ways.Select(way =>
        {
            var installed = harness.Installed && harness.Way == way.Way;
            var packaged = MaintenanceWays.Packaged.Contains(way.Way, StringComparer.Ordinal);
            var text = installed ? way.Available ? "so ist sie installiert" : $"so ist sie installiert · {way.Problem}"
                : way.Available ? "der Hub kann darüber ausführen"
                : way.Problem ?? "der Hub kann darüber nichts ausführen";
            return new WayLine(
                way.Way,
                Way(way.Way),
                way.Package ?? string.Empty,
                text,
                way.Available,
                installed,
                CanName: harness.Installed && harness.Problem is null && packaged && !installed
                    && MaintenanceRules.PackageProblem(way.Way, way.Package) is null,
                CanInstall: !harness.Installed && harness.Enabled && harness.Problem is null && packaged && way.Available);
        }),
    ];

    /// <summary>Warum die Karte „Wege" leer ist; null, wenn sie Zeilen hat.</summary>
    public static string? NoWays(Harness harness) =>
        harness.Ways.Count > 0 ? null
        : harness.Homepage is { } page ? $"Die CLI nennt keinen Weg, über den der Hub etwas ausführen könnte. Du installierst und aktualisierst sie selbst, nach der Anleitung auf {page}."
        : "Die CLI nennt keinen Weg, über den der Hub etwas ausführen könnte. Du installierst und aktualisierst sie selbst.";

    /// <summary>
    /// Der Plan für die Karte. Der Dienst hat ihn gebaut und nichts ausgeführt; freigeben lässt er sich nur,
    /// wenn er eine Befehlszeile trägt und nichts dagegen spricht.
    /// </summary>
    /// <param name="titles">Die Titel der laufenden Sitzungen nach ihrer Kennung.</param>
    public static PlanView Plan(MaintenancePlan plan, Harness harness, Func<string, string?> titles)
    {
        var facts = new List<FactLine>();
        if (plan.Way is not null)
        {
            facts.Add(new FactLine("Weg", Way(plan.Way)));
        }

        if (plan.Stays.Count > 0)
        {
            facts.Add(new FactLine("Bleibt", string.Join("; ", plan.Stays)));
        }

        if (plan.Sessions.Count > 0)
        {
            facts.Add(new FactLine("Läuft gerade", string.Join(", ", plan.Sessions.Select(id => titles(id) ?? id))));
        }

        var canRun = plan.Command is { Count: > 0 } && plan.Blocked is null && plan.Manual is null && plan.Way is not null;
        var hint = !canRun ? null
            : plan.Action == MaintenanceAction.Remove && harness.Capabilities.Mcp
                ? "Der Befehl läuft als Sitzung im Hub; Rückfragen beantwortest du dort im Terminal. Trägt die CLI einen MCP-Eintrag des Hubs, bleibt er stehen: entfernen lässt er sich vorher unter „Abgleich“."
            : "Der Befehl läuft als Sitzung im Hub; Rückfragen beantwortest du dort im Terminal.";
        return new PlanView(
            $"Plan: {Action(plan.Action)}",
            plan.Command is { Count: > 0 } command ? McpRules.Line(command) : null,
            facts,
            plan.Blocked ?? plan.Manual ?? (canRun ? null : "Der Hub führt dafür nichts aus."),
            hint,
            canRun);
    }

    /// <summary>
    /// Was eine Verwaltungssitzung statt eines Profils nennt: sie hat keines (Regel 9). Null, wenn die
    /// Sitzung keine Verwaltungssitzung ist.
    /// </summary>
    public static string? MaintenanceLabel(Session session) =>
        session.Maintenance is { } maintenance ? $"Verwaltung · {Way(maintenance.Way)}" : null;
}
