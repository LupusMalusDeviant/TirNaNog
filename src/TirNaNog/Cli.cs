using System.Reflection;
using TirNaNog.Commands;

namespace TirNaNog;

/// <summary>Exit-Codes sind Teil der Schnittstelle: Skripte und Agenten verlassen sich darauf.</summary>
internal enum ExitCode
{
    Ok = 0,
    Failed = 1,
    Usage = 2,
}

/// <summary>Der Kern ohne Console: Ein- und Ausgabe kommen herein, damit Tests ihn direkt aufrufen.</summary>
internal static class Cli
{
    /// <summary>Der Name, unter dem die Befehlszeile aufgerufen wird (Vertrag 0001); die Kurzform ist tnn.</summary>
    public const string Name = "tirnanog";

    // Ein Eintrag je Befehl fuer die Hilfe. brokkr add command traegt zwischen den Marken ein; Marken stehen lassen.
    private static readonly (string Call, string Text)[] Commands =
    [
        // >>> brokkr:usage
        ("serve [--stop]", "startet den Dienst; läuft er schon, wird das gemeldet. Mit --stop: beendet ihn"),
        ("ls [--all]", "zeigt die Sitzungen, mit --all auch die beendeten"),
        ("new --profile <id> [--cwd <ordner>] [--title <text>] [--project <id> [--worktree [<name>]]]",
            "startet eine Sitzung und nennt ihre Kennung; mit --worktree in einem neuen Git-Worktree des Projekts"),
        ("send <sitzung> <text> [--no-submit]", "tippt <text> in die Sitzung, ohne --no-submit mit Enter"),
        ("stop <sitzung> [--kill]", "beendet die Sitzung: erst Strg+C, mit --kill sofort"),
        ("signal --event <name>", "meldet ein Ereignis der CLI an den Dienst (für Hooks)"),
        ("project ls | add <ordner> [--name <text>] | rm <projekt>", "zeigt die Projekte, merkt einen Ordner als Projekt oder nimmt eines aus der Liste"),
        ("source ls | start <quelle> | stop <quelle> | key <quelle> [--clear]",
            "zeigt die Modell-Quellen, startet eine oder stoppt eine, die der Hub gestartet hat; key speichert den "
            + "Schlüssel einer Quelle im Schlüsselspeicher (fragt verdeckt danach oder liest eine Zeile von der "
            + "Standardeingabe), --clear löscht ihn"),
        ("profile ls", "zeigt die Profile: CLI, worüber sie läuft, Quelle, Modell und ob sie startbar ist"),
        ("usage [--refresh]", "zeigt je CLI, wie viel vom Abo verbraucht ist; --refresh liest vorher neu"),
        ("statusline", "Statuszeile für Claude Code in einer Sitzung des Hubs: meldet das Kontingent, schreibt eine Zeile"),
        ("skills [sync [--only <name>]… [--force <name>]… [--yes] | exclude <name> | include <name>]",
            "zeigt, wie die Skills zwischen Claude Code und dem Ordner der anderen CLIs stehen; sync schreibt nach Rückfrage, "
            + "exclude nimmt einen Skill aus"),
        ("mcp [--check | set <url> [--name <name>] [--token-var <VAR>] | apply <cli> [--replace] [--yes] | remove <cli> [--yes]]",
            "zeigt, wie der MCP-Eintrag in den CLIs steht (--check fragt sie neu); set legt ihn fest, apply und remove führen "
            + "nach Rückfrage den mcp-Befehl der CLI aus"),
        ("gates [<sitzung>] [--clear <gate>]",
            "zeigt, welche Hausregel in welcher Sitzung sperrt und warum; --clear nimmt eine Sperre aus der Anzeige, "
            + "am Gate ändert das nichts"),
        ("cli ls | add <datei> | forget <cli> | enable <cli> | disable <cli>",
            "zeigt alle CLIs, die der Hub kennt, mit Herkunft, Fassung und Weg; add nimmt die Beschreibung einer weiteren "
            + "CLI aus einer Datei auf, forget nimmt eine eigene Beschreibung wieder heraus (das Programm bleibt); disable "
            + "schaltet eine CLI im Hub ab, enable wieder an"),
        ("cli install <cli> [--way <weg>] [--yes] | update <cli> … | remove <cli> … | check <cli> | way <cli> <weg> | way <cli> --clear",
            "install, update und remove zeigen die Befehlszeile, fragen nach und lassen sie als sichtbare Sitzung im Hub "
            + "laufen; check fragt den Paketverwalter nach der neuesten Fassung; way nennt dem Hub, ob eine CLI über npm "
            + "oder winget installiert ist, --clear nimmt die Angabe zurück"),
        ("secrets [password | unlock | lock | reset [--yes]]",
            "zeigt den Stand des Schlüsselspeichers für die Schlüssel der Quellen; password setzt sein Passwort oder ändert "
            + "es, unlock schließt auf, lock schließt zu, reset leert ihn nach Rückfrage. Das Passwort fragt der Befehl "
            + "verdeckt ab oder liest es als Zeile von der Standardeingabe, nie als Argument"),
        // <<< brokkr:usage
        ("--version", "Version"),
        ("--help", "diese Hilfe"),
    ];

    private static readonly AsyncLocal<CliHost?> Ambient = new();

    public static string Usage { get; } =
        $"{Name} - Tír na nÓg, eine Oberfläche für alle Agent-CLIs\n\nAufruf:\n"
        + string.Concat(Commands.Select(c => $"  {Name} {c.Call}\n      {c.Text}\n"))
        + "\nJeder Befehl außer serve und signal kennt --json für die rohe Antwort des Dienstes.\n"
        + "Exit-Codes: 0 ok, 1 fehlgeschlagen, 2 falscher Aufruf.";

    public static string Version =>
        typeof(Cli).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";

    /// <summary>Die Umgebung des laufenden Aufrufs; die Befehle holen sie hier ab.</summary>
    public static CliHost Host =>
        Ambient.Value ?? throw new InvalidOperationException("Kein Aufruf im Gang: Cli.Run setzt die Umgebung.");

    public static ExitCode Run(IReadOnlyList<string> args, TextWriter output, TextWriter error, CliHost host)
    {
        var previous = Ambient.Value;
        Ambient.Value = host;
        try
        {
            return Run(args, output, error);
        }
        finally
        {
            Ambient.Value = previous;
        }
    }

    private static ExitCode Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        switch (args)
        {
            case [] or ["--help"] or ["-h"]:
                output.WriteLine(Usage);
                return args.Count == 0 ? ExitCode.Usage : ExitCode.Ok;
            case ["--version"]:
                output.WriteLine(Version);
                return ExitCode.Ok;
            // >>> brokkr:commands
            case ["serve", ..]:
                return Serve.Run([.. args.Skip(1)], output, error);
            case ["ls", ..]:
                return Ls.Run([.. args.Skip(1)], output, error);
            case ["new", ..]:
                return New.Run([.. args.Skip(1)], output, error);
            case ["send", ..]:
                return Send.Run([.. args.Skip(1)], output, error);
            case ["stop", ..]:
                return Stop.Run([.. args.Skip(1)], output, error);
            case ["signal", ..]:
                return Signal.Run([.. args.Skip(1)], output, error);
            case ["project", ..]:
                return Project.Run([.. args.Skip(1)], output, error);
            case ["source", ..]:
                return Source.Run([.. args.Skip(1)], output, error);
            case ["profile", ..]:
                return Profile.Run([.. args.Skip(1)], output, error);
            case ["usage", ..]:
                // Ausgeschrieben, weil Usage und Commands in dieser Klasse schon der Hilfetext und seine Zeilen sind.
                return global::TirNaNog.Commands.Usage.Run([.. args.Skip(1)], output, error);
            case ["statusline", ..]:
                return Statusline.Run([.. args.Skip(1)], output, error);
            case ["skills", ..]:
                return Skills.Run([.. args.Skip(1)], output, error);
            case ["mcp", ..]:
                return Mcp.Run([.. args.Skip(1)], output, error);
            case ["gates", ..]:
                return Gates.Run([.. args.Skip(1)], output, error);
            // Der Befehl heißt cli; die Klasse nicht, weil Cli schon diese hier ist.
            case ["cli", ..]:
                return Clis.Run([.. args.Skip(1)], output, error);
            case ["secrets", ..]:
                return Secrets.Run([.. args.Skip(1)], output, error);
            // <<< brokkr:commands
            default:
                error.WriteLine($"Unbekannter Aufruf: {string.Join(' ', args)}");
                error.WriteLine($"Hilfe: {Name} --help");
                return ExitCode.Usage;
        }
    }
}
