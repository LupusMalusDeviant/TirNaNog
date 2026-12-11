using System.Text.Json.Serialization;

namespace TirNaNog.Core;

/// <summary>Was die Verwaltung mit einer CLI tut (Vertrag 0008, Teil B).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<MaintenanceAction>))]
public enum MaintenanceAction
{
    [JsonStringEnumMemberName("install")]
    Install,

    [JsonStringEnumMemberName("update")]
    Update,

    [JsonStringEnumMemberName("remove")]
    Remove,
}

/// <summary>Die Wege, die der Hub kennt. Eine Beschreibung kann andere nennen; die benutzt er nicht.</summary>
public static class MaintenanceWays
{
    public const string Npm = "npm";

    public const string Winget = "winget";

    /// <summary>Der eigene Befehl der CLI zum Aktualisieren oder Entfernen; installieren kann er nicht.</summary>
    public const string Own = "eigen";

    /// <summary>Die Wege über einen Paketverwalter. Ihr Name ist zugleich das Programm, das sie ausführt.</summary>
    public static IReadOnlyList<string> Packaged { get; } = [Npm, Winget];
}

/// <summary>Ein Weg einer CLI, wie <c>Harness.ways</c> ihn zeigt.</summary>
/// <param name="Package">Der Paketname; null beim eigenen Befehl.</param>
/// <param name="Available">false: der Hub kann über diesen Weg nichts ausführen; <paramref name="Problem"/> sagt, warum.</param>
public sealed record HarnessWay(string Way, string? Package, bool Available, string? Problem);

/// <summary>
/// Der Plan einer Verwaltungsaktion (Regel 8): was der Hub ausführen würde, oder warum er nichts ausführt.
/// </summary>
/// <param name="Way">Der Weg, den der Plan nimmt; null: es gibt keinen.</param>
/// <param name="Command">Die Befehlszeile, Programm zuerst; null: der Hub führt nichts aus.</param>
/// <param name="Blocked">Der Grund, warum jetzt nichts ausgeführt wird.</param>
/// <param name="Manual">Was der Nutzer selbst tun muss, weil es keinen Weg gibt (Regel 11).</param>
/// <param name="Sessions">Die Kennungen der laufenden Sitzungen dieser CLI.</param>
/// <param name="Stays">Was die Aktion nicht anfasst.</param>
public sealed record MaintenancePlan(
    string HarnessId,
    MaintenanceAction Action,
    string? Way,
    IReadOnlyList<string>? Command,
    string? Blocked,
    string? Manual,
    IReadOnlyList<string> Sessions,
    IReadOnlyList<string> Stays);

/// <summary>Kennzeichnet eine Sitzung, in der ein Verwaltungsbefehl läuft (<c>Session.maintenance</c>).</summary>
public sealed record SessionMaintenance(string HarnessId, MaintenanceAction Action, string Way);

/// <summary>Was die Verwaltung über eine CLI wissen muss, um einen Plan zu bauen. Kommt vom Dienst.</summary>
/// <param name="Program">Das Programm der CLI, für ihren eigenen Befehl.</param>
/// <param name="Installed">Ob der Dienst das Programm gefunden hat.</param>
/// <param name="Enabled">false: die CLI ist im Hub abgeschaltet (Regel 14).</param>
/// <param name="KnownWay">Der Weg, auf dem sie installiert ist; null: unbekannt (Regel 10).</param>
/// <param name="Ways">Die Wege, die Beschreibung oder Adapter nennen.</param>
/// <param name="UpdateArguments">Der eigene Befehl zum Aktualisieren; null: keiner.</param>
/// <param name="UninstallArguments">Der eigene Befehl zum Entfernen; null: keiner.</param>
/// <param name="Tools">Die Paketverwalter, die auf dem Rechner zu finden sind.</param>
public sealed record MaintenanceSubject(
    string HarnessId,
    string Name,
    string? Homepage,
    string Program,
    bool Installed,
    bool Enabled,
    string? KnownWay,
    IReadOnlyList<DescribedWay> Ways,
    IReadOnlyList<string>? UpdateArguments,
    IReadOnlyList<string>? UninstallArguments,
    IReadOnlyList<string> Tools);

/// <summary>
/// Die Verwaltung ohne Ein- und Ausgabe (Vertrag 0008, Regeln 8 bis 12 und 15, Nachträge N1 bis N5): je Weg
/// genau ein Muster, die Form der Paketnamen und der Plan. Hier wird nichts ausgeführt; der Dienst zeigt den
/// Plan und startet seine Befehlszeile erst nach der Freigabe, als sichtbare Sitzung.
/// </summary>
public static class MaintenanceRules
{
    /// <summary>Längster Paketname bei <c>npm</c> (die Grenze der Paketquelle).</summary>
    public const int MaxNpmPackageLength = 214;

    /// <summary>Längste Kennung bei <c>winget</c>.</summary>
    public const int MaxWingetPackageLength = 255;

    private const string NpmCharacters = "abcdefghijklmnopqrstuvwxyz0123456789-._~";

    private const string WingetCharacters = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789.+_-";

    /// <summary>
    /// Schalter, die eine Rückfrage überspringen oder still machen (N3). Kein Muster enthält einen, und ein
    /// eigener Befehl mit einem wird nicht ausgeführt: Lizenz, Quellenvereinbarung und „wirklich entfernen?"
    /// beantwortet der Nutzer in der Sitzung selbst.
    /// </summary>
    public static IReadOnlyList<string> PromptSkippingSwitches { get; } =
    [
        "--force", "-f", "--yes", "-y", "--assume-yes", "--no-confirm", "--noconfirm", "--non-interactive",
        "--silent", "--accept-package-agreements", "--accept-source-agreements", "--disable-interactivity",
    ];

    /// <summary>Ob der Hub den Weg kennt: einer über einen Paketverwalter oder der eigene Befehl.</summary>
    public static bool IsWay(string? way) => way is MaintenanceWays.Npm or MaintenanceWays.Winget or MaintenanceWays.Own;

    /// <summary>
    /// Warum der Paketname für diesen Weg nicht taugt; null: er taugt. <c>npm</c>: ein Name mit oder ohne
    /// Bereich, ohne Fassung, Adresse oder Pfad. <c>winget</c>: eine Kennung aus Buchstaben, Ziffern,
    /// <c>.</c>, <c>+</c>, <c>_</c> und <c>-</c>.
    /// </summary>
    public static string? PackageProblem(string way, string? package)
    {
        if (string.IsNullOrEmpty(package))
        {
            return "Der Paketname fehlt.";
        }

        switch (way)
        {
            case MaintenanceWays.Npm:
                {
                    var name = package;
                    if (package[0] == '@')
                    {
                        var slash = package.IndexOf('/', StringComparison.Ordinal);
                        if (slash < 2 || !IsNpmPart(package[1..slash]))
                        {
                            return $"„{package}“ ist kein Paketname für npm: nach @ steht ein Bereich, dann / und der Name.";
                        }

                        name = package[(slash + 1)..];
                    }

                    return package.Length <= MaxNpmPackageLength && IsNpmPart(name)
                        ? null
                        : $"„{package}“ ist kein Paketname für npm: ein Name aus Kleinbuchstaben, Ziffern, - . _ ~, "
                            + "mit oder ohne Bereich, ohne Fassung, Adresse oder Pfad.";
                }

            case MaintenanceWays.Winget:
                return package.Length <= MaxWingetPackageLength
                    && char.IsAsciiLetterOrDigit(package[0])
                    && package.All(WingetCharacters.Contains)
                        ? null
                        : $"„{package}“ ist keine Kennung für winget: Buchstaben, Ziffern, . + _ -, vorn ein Buchstabe oder eine Ziffer.";

            default:
                return $"Den Weg „{way}“ kennt der Hub nicht.";
        }
    }

    /// <summary>
    /// Die Befehlszeile eines Wegs über einen Paketverwalter, Programm zuerst: das eine Muster je Weg und
    /// Aktion. Nur der Paketname kommt von außen; er muss <see cref="PackageProblem"/> bestanden haben.
    /// </summary>
    public static IReadOnlyList<string> Command(string way, MaintenanceAction action, string package)
    {
        if (PackageProblem(way, package) is { } problem)
        {
            throw new ArgumentException(problem, nameof(package));
        }

        return (way, action) switch
        {
            (MaintenanceWays.Npm, MaintenanceAction.Install) => ["npm", "install", "--global", package],
            (MaintenanceWays.Npm, MaintenanceAction.Update) => ["npm", "install", "--global", package + "@latest"],
            (MaintenanceWays.Npm, MaintenanceAction.Remove) => ["npm", "uninstall", "--global", package],
            (MaintenanceWays.Winget, MaintenanceAction.Install) => ["winget", "install", "--id", package, "--exact", "--source", "winget"],
            (MaintenanceWays.Winget, MaintenanceAction.Update) => ["winget", "upgrade", "--id", package, "--exact", "--source", "winget"],
            (MaintenanceWays.Winget, MaintenanceAction.Remove) => ["winget", "uninstall", "--id", package, "--exact"],
            _ => throw new ArgumentException($"Den Weg „{way}“ kennt der Hub nicht.", nameof(way)),
        };
    }

    /// <summary>
    /// Der Auskunftsbefehl nach der neuesten Fassung (Regel 17, N1). Er läuft ohne Terminal und fragt die
    /// Paketquelle, nie einen Modell-Anbieter; deshalb darf er, anders als die Muster oben, Rückfragen
    /// abstellen.
    /// </summary>
    public static IReadOnlyList<string> CheckCommand(string way, string package)
    {
        if (PackageProblem(way, package) is { } problem)
        {
            throw new ArgumentException(problem, nameof(package));
        }

        return way switch
        {
            MaintenanceWays.Npm => ["npm", "view", package, "version"],
            _ =>
            [
                "winget", "list", "--id", package, "--exact", "--upgrade-available", "--disable-interactivity",
                "--output-locale", "en-US",
            ],
        };
    }

    /// <summary>So meldet <c>winget list --upgrade-available</c>, dass es für das Paket nichts Neueres zeigt.</summary>
    public const string WingetNothingNewer = "No installed package found";

    /// <summary>
    /// Liest die neueste Fassung aus der Ausgabe von <see cref="CheckCommand"/>; null: sie nennt keine.
    /// <c>npm view</c> gibt die Fassung allein auf einer Zeile aus. <c>winget list</c> zeigt eine Zeile mit
    /// Kennung, installierter und verfügbarer Fassung; zeigt es das Paket nicht, gibt es dort nichts Neueres,
    /// und es gilt die installierte.
    /// </summary>
    /// <param name="installed">Die Fassung, die auf dem Rechner ist; null: unbekannt.</param>
    public static string? ParseLatest(string way, string package, string? output, string? installed)
    {
        if (string.IsNullOrWhiteSpace(output))
        {
            return null;
        }

        var lines = output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (way == MaintenanceWays.Npm)
        {
            return lines.FirstOrDefault(IsVersion);
        }

        foreach (var line in lines)
        {
            var tokens = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var at = Array.FindIndex(tokens, token => string.Equals(token, package, StringComparison.OrdinalIgnoreCase));
            if (at < 0)
            {
                continue;
            }

            // Hinter der Kennung: installierte Fassung (bei unbekannter mit „<“ davor), verfügbare, Quelle.
            var rest = tokens.Skip(at + 1).Where(token => token != "<").ToArray();
            if (rest.Length >= 2 && IsVersion(rest[1]))
            {
                return rest[1];
            }

            if (rest.Length >= 1 && IsVersion(rest[0]))
            {
                return rest[0];
            }
        }

        return output.Contains(WingetNothingNewer, StringComparison.OrdinalIgnoreCase) ? installed : null;
    }

    /// <summary>Eine Fassung, wie Paketverwalter sie nennen: vorn eine Ziffer, dann Ziffern, Buchstaben, <c>. + - _</c>.</summary>
    public static bool IsVersion(string? text) =>
        text is { Length: > 0 and <= 64 }
        && char.IsAsciiDigit(text[0])
        && text.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '+' or '-' or '_');

    /// <summary>
    /// Der erste Schalter der Liste, der eine Rückfrage überspringt; null: keiner. Auch in der Form
    /// <c>--force=true</c>.
    /// </summary>
    public static string? FindPromptSkipping(IReadOnlyList<string> arguments)
    {
        foreach (var argument in arguments)
        {
            var equals = argument.IndexOf('=', StringComparison.Ordinal);
            var name = equals > 0 ? argument[..equals] : argument;
            if (PromptSkippingSwitches.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                return name;
            }
        }

        return null;
    }

    /// <summary>
    /// Der Weg, den der Fundort eindeutig zeigt (Regel 10): <c>npm</c>, wenn das Programm im Ordner der
    /// globalen npm-Pakete liegt. Sonst null: der Hub rät nicht.
    /// </summary>
    /// <param name="npmFolder">Der Ordner, in den <c>npm install --global</c> Programme legt; null: unbekannt.</param>
    public static string? WayOfLocation(string? programPath, string? npmFolder)
    {
        if (string.IsNullOrWhiteSpace(programPath) || string.IsNullOrWhiteSpace(npmFolder))
        {
            return null;
        }

        var folder = npmFolder.Replace('/', '\\').TrimEnd('\\');
        var path = programPath.Replace('/', '\\');
        var cut = path.LastIndexOf('\\');
        return cut > 0 && string.Equals(path[..cut].TrimEnd('\\'), folder, StringComparison.OrdinalIgnoreCase)
            ? MaintenanceWays.Npm
            : null;
    }

    /// <summary>
    /// Die Wege einer CLI für <c>Harness.ways</c>: was Beschreibung oder Adapter nennen, je mit dem Grund,
    /// wenn der Hub darüber nichts ausführen kann, und zuletzt der eigene Befehl, wenn es einen gibt.
    /// </summary>
    public static IReadOnlyList<HarnessWay> Ways(MaintenanceSubject subject)
    {
        var ways = new List<HarnessWay>();
        foreach (var described in subject.Ways)
        {
            var problem = !MaintenanceWays.Packaged.Contains(described.Way, StringComparer.Ordinal)
                ? $"Den Weg „{described.Way}“ kennt der Hub nicht."
                : PackageProblem(described.Way, described.Package) ?? ToolProblem(subject, described.Way);
            ways.Add(new HarnessWay(described.Way, described.Package, problem is null, problem));
        }

        if (subject.UpdateArguments is not null || subject.UninstallArguments is not null)
        {
            var problem = OwnProblem(subject.UpdateArguments) ?? OwnProblem(subject.UninstallArguments)
                ?? (subject.Installed ? null : $"{subject.Name} ist nicht installiert; ihr eigener Befehl geht erst danach.");
            ways.Add(new HarnessWay(MaintenanceWays.Own, null, problem is null, problem));
        }

        return ways;
    }

    /// <summary>
    /// Baut den Plan (Regel 8). Ohne <paramref name="way"/> wählt der Hub: beim Installieren den ersten Weg
    /// der CLI, den er ausführen kann; beim Aktualisieren und Entfernen den eigenen Befehl der CLI, wenn es
    /// einen gibt (N2), sonst den Weg, auf dem sie installiert ist. Gibt es keinen, sagt der Plan, was der
    /// Nutzer selbst tut (Regel 11).
    /// </summary>
    /// <param name="running">Die Kennungen der laufenden Sitzungen dieser CLI.</param>
    /// <param name="maintaining">true: unter ihnen ist eine Verwaltungssitzung; eine zweite gibt es nicht.</param>
    public static MaintenancePlan Plan(
        MaintenanceSubject subject, MaintenanceAction action, string? way, IReadOnlyList<string> running, bool maintaining = false)
    {
        var plan = new MaintenancePlan(subject.HarnessId, action, way, null, null, null, running, Stays(action, way));
        if (way is not null && !IsWay(way))
        {
            return plan with { Blocked = $"Den Weg „{way}“ kennt der Hub nicht. Es gibt npm, winget und eigen." };
        }

        if (maintaining)
        {
            return plan with { Blocked = $"Für {subject.Name} läuft schon eine Verwaltungssitzung. Erst wenn sie beendet ist, geht die nächste." };
        }

        if (!subject.Enabled)
        {
            return plan with { Blocked = $"{subject.Name} ist im Hub abgeschaltet. Anschalten mit: tirnanog cli enable {subject.HarnessId}" };
        }

        if (action == MaintenanceAction.Install)
        {
            return Install(subject, way, plan);
        }

        if (!subject.Installed)
        {
            return plan with { Blocked = $"{subject.Name} ist auf diesem Rechner nicht installiert." };
        }

        var chosen = way ?? (OwnArguments(subject, action) is not null ? MaintenanceWays.Own : subject.KnownWay);
        plan = plan with { Way = chosen, Stays = Stays(action, chosen) };
        if (chosen is null)
        {
            // Nennt die CLI ein Paket, kann der Nutzer dem Hub den Weg sagen; dann führt der Hub es aus.
            var named = NameableWays(subject);
            var hint = named.Count == 0
                ? string.Empty
                : $" Ist sie über {string.Join(" oder ", named)} installiert, nenne dem Hub den Weg: "
                    + $"tirnanog cli way {subject.HarnessId} {(named.Count == 1 ? named[0] : $"<{string.Join('|', named)}>")}";
            return plan with { Manual = Manual(subject, action, "Der Hub weiß nicht, auf welchem Weg sie installiert ist") + hint };
        }

        IReadOnlyList<string> command;
        if (chosen == MaintenanceWays.Own)
        {
            if (OwnArguments(subject, action) is not { } arguments)
            {
                return plan with { Blocked = $"{subject.Name} hat keinen eigenen Befehl zum {Verb(action)}." };
            }

            if (OwnProblem(arguments) is { } ownProblem)
            {
                return plan with { Blocked = ownProblem };
            }

            command = [subject.Program, .. arguments];
        }
        else
        {
            if (subject.KnownWay != chosen)
            {
                // Regel 10: der Hub rät nicht, womit eine CLI installiert wurde.
                return plan with
                {
                    Blocked = $"Der Hub weiß nicht, dass {subject.Name} über {chosen} installiert ist. "
                        + $"Nennen mit: tirnanog cli way {subject.HarnessId} {chosen}",
                };
            }

            if (Packaged(subject, chosen, out var package) is { } problem)
            {
                return plan with { Blocked = problem };
            }

            command = Command(chosen, action, package);
        }

        // Regel 12: der Hub beendet keine Sitzung, um eine CLI zu ändern.
        return running.Count > 0
            ? plan with
            {
                Blocked = $"Solange eine Sitzung von {subject.Name} läuft, geht das nicht "
                    + $"(es {(running.Count == 1 ? "läuft eine" : $"laufen {running.Count}")}). Der Hub beendet sie nicht.",
            }
            : plan with { Command = command };
    }

    /// <summary>Ob zwei Befehlszeilen dieselbe sind; daran erkennt der Dienst einen veralteten Plan (Regel 8).</summary>
    public static bool SameCommand(IReadOnlyList<string>? shown, IReadOnlyList<string>? built) =>
        shown is not null && built is not null && shown.SequenceEqual(built, StringComparer.Ordinal);

    /// <summary>Der Titel der Verwaltungssitzung (Regel 9): Aktion und CLI.</summary>
    public static string Title(MaintenanceAction action, string name) => action switch
    {
        MaintenanceAction.Install => $"Installieren: {name}",
        MaintenanceAction.Update => $"Aktualisieren: {name}",
        _ => $"Entfernen: {name}",
    };

    private static MaintenancePlan Install(MaintenanceSubject subject, string? way, MaintenancePlan plan)
    {
        if (subject.Installed)
        {
            return plan with { Blocked = $"{subject.Name} ist schon installiert. Aktualisieren mit: tirnanog cli update {subject.HarnessId}" };
        }

        if (way == MaintenanceWays.Own)
        {
            return plan with { Blocked = "Installieren geht nur über einen Paketverwalter: der eigene Befehl einer CLI setzt voraus, dass sie da ist." };
        }

        // Ohne Vorgabe der erste Weg, den der Hub ausführen kann.
        var chosen = way ?? Ways(subject).FirstOrDefault(candidate => candidate.Available && candidate.Way != MaintenanceWays.Own)?.Way;
        if (chosen is null)
        {
            var first = Ways(subject).FirstOrDefault(candidate => candidate.Way != MaintenanceWays.Own);
            return first is null
                ? plan with { Manual = Manual(subject, MaintenanceAction.Install, "Für sie gibt es keinen Weg über einen Paketverwalter") }
                : plan with { Way = first.Way, Blocked = first.Problem };
        }

        plan = plan with { Way = chosen };
        return Packaged(subject, chosen, out var package) is { } problem
            ? plan with { Blocked = problem }
            : plan with { Command = Command(chosen, MaintenanceAction.Install, package) };
    }

    /// <summary>Der Paketname der CLI für diesen Weg, oder warum der Hub über ihn nichts ausführt.</summary>
    private static string? Packaged(MaintenanceSubject subject, string way, out string package)
    {
        package = subject.Ways.FirstOrDefault(described => described.Way == way)?.Package ?? string.Empty;
        return package.Length == 0
            ? $"Für {subject.Name} ist kein Paket für {way} genannt."
            : PackageProblem(way, package) ?? ToolProblem(subject, way);
    }

    private static string? ToolProblem(MaintenanceSubject subject, string way) =>
        subject.Tools.Contains(way, StringComparer.Ordinal) ? null : $"{way} ist auf diesem Rechner nicht zu finden.";

    private static IReadOnlyList<string>? OwnArguments(MaintenanceSubject subject, MaintenanceAction action) => action switch
    {
        MaintenanceAction.Update => subject.UpdateArguments,
        MaintenanceAction.Remove => subject.UninstallArguments,
        _ => null,
    };

    private static string? OwnProblem(IReadOnlyList<string>? arguments) =>
        arguments is not null && FindPromptSkipping(arguments) is { } skipping
            ? $"{skipping} überspringt eine Rückfrage. Einen solchen Befehl führt der Hub nicht aus."
            : null;

    /// <summary>
    /// Die Wege, die der Nutzer für diese CLI nennen kann (<c>harness.setWay</c>): ein Paketverwalter, für
    /// den sie ein Paket mit gültigem Namen nennt. Leer: es gibt nichts zu nennen.
    /// </summary>
    public static IReadOnlyList<string> NameableWays(MaintenanceSubject subject) =>
        [.. subject.Ways
            .Where(described => MaintenanceWays.Packaged.Contains(described.Way, StringComparer.Ordinal)
                && PackageProblem(described.Way, described.Package) is null)
            .Select(described => described.Way)
            .Distinct(StringComparer.Ordinal)];

    private static string Manual(MaintenanceSubject subject, MaintenanceAction action, string because) =>
        $"{because}. {Sentence(action)} {subject.Name} selbst"
        + (subject.Homepage is null ? "; eine Seite mit der Anleitung nennt die Beschreibung nicht." : $", nach der Anleitung auf {subject.Homepage}.")
        + (action == MaintenanceAction.Install ? " Danach erkennt der Hub sie." : string.Empty);

    private static string Sentence(MaintenanceAction action) => action switch
    {
        MaintenanceAction.Install => "Installiere",
        MaintenanceAction.Update => "Aktualisiere",
        _ => "Entferne",
    };

    private static string Verb(MaintenanceAction action) => action switch
    {
        MaintenanceAction.Install => "Installieren",
        MaintenanceAction.Update => "Aktualisieren",
        _ => "Entfernen",
    };

    /// <summary>
    /// Was die Aktion nicht anfasst (Regel 15). Beim eigenen Befehl einer CLI entscheidet die CLI, was sie
    /// mitnimmt; zusagen kann der Hub dann nur, was er selbst hält.
    /// </summary>
    private static IReadOnlyList<string> Stays(MaintenanceAction action, string? way) => (action, way) switch
    {
        (MaintenanceAction.Remove, MaintenanceWays.Own) => ["Profile im Hub für diese CLI"],
        (MaintenanceAction.Remove, _) => ["Einstellungen und Anmeldung der CLI", "Verlauf der CLI", "Profile im Hub für diese CLI"],
        _ => ["Einstellungen und Anmeldung der CLI"],
    };

    private static bool IsNpmPart(string part) =>
        part.Length > 0 && part[0] is not ('.' or '_' or '-') && part.All(NpmCharacters.Contains);
}
