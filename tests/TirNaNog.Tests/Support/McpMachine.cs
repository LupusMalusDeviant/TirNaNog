using System.Text.Json;

namespace TirNaNog.Tests.Support;

/// <summary>Die vier CLIs und eine Shell, nachgestellt; jede führt ihre Einträge im Speicher.</summary>
internal sealed class McpMachine
{
    public McpMachine()
    {
        Host = new FakeHost()
            .Install("claude", "2.1.340 (Claude Code)")
            .Install("codex", "codex-cli 0.175.0")
            .Install("opencode", "2.2.5")
            .Install("agy", "1.4.0")
            .Install("powershell", "5.1");
        Host.OnQuery = Answer;
    }

    public FakeHost Host { get; }

    /// <summary>Je CLI: Name des Eintrags und seine Adresse (null: ein stdio-Eintrag).</summary>
    public Dictionary<string, Dictionary<string, string?>> Entries { get; } = new()
    {
        ["claude"] = [],
        ["codex"] = [],
        ["opencode"] = [],
        ["agy"] = [],
    };

    /// <summary>CLIs, deren ändernde Befehle nicht antworten.</summary>
    public HashSet<string> Dead { get; } = [];

    /// <summary>
    /// CLIs, deren ändernde Befehle ändern, von denen der Dienst aber kein Ergebnis bekommt: die Frist lief
    /// ab, nachdem der Eintrag geschrieben war.
    /// </summary>
    public HashSet<string> Mute { get; } = [];

    /// <summary>
    /// CLIs, deren ändernde Befehle enden und ein Kind zurücklassen, das die Ausgabe offen hält: der Dienst
    /// bekommt den Exitcode, aber keine Ausgabe. Ob sie ändern und womit sie enden, sagen die anderen Mengen.
    /// </summary>
    public HashSet<string> Lingering { get; } = [];

    /// <summary>CLIs, deren ändernde Befehle antworten, aber nichts ändern.</summary>
    public HashSet<string> Deaf { get; } = [];

    /// <summary>CLIs, deren Lesebefehl etwas ausgibt, das niemand deuten kann.</summary>
    public HashSet<string> Garbled { get; } = [];

    /// <summary>CLIs, deren ändernde Befehle nichts ändern, eine Meldung ausgeben und mit dem Exitcode 1 enden.</summary>
    public HashSet<string> Failing { get; } = [];

    /// <summary>CLIs, deren ändernde Befehle ändern und trotzdem mit dem Exitcode 1 enden.</summary>
    public HashSet<string> Sloppy { get; } = [];

    /// <summary>Was ein gescheiterter Befehl ausgibt; nichts davon darf den Dienst verlassen.</summary>
    public const string Refusal = "abgelehnt: KOPFWERT";

    /// <summary>CLIs, deren Lesebefehl nach dem ersten ändernden Befehl nichts Deutbares mehr ausgibt.</summary>
    public HashSet<string> Blinded { get; } = [];

    /// <summary>Einträge, die in Codex abgeschaltet sind.</summary>
    public HashSet<string> Off { get; } = [];

    /// <summary>Die Befehle einer CLI, die mit diesen Worten beginnen, in der Reihenfolge, in der sie liefen.</summary>
    public List<string> Ran(string program, string start = "mcp")
    {
        lock (Host.Queries)
        {
            return [.. Host.Queries
                .Where(query => query.Path == Host.Programs[program] && query.Arguments.StartsWith(start, StringComparison.Ordinal))
                .Select(query => query.Arguments)];
        }
    }

    /// <summary>Alles, was einen Rechner ändern würde: jedes „mcp add" und „mcp remove", gleich welcher CLI.</summary>
    public List<string> Changes() =>
        [.. Entries.Keys.SelectMany(program => Ran(program).Where(a => a.StartsWith("mcp add", StringComparison.Ordinal) || a.StartsWith("mcp remove", StringComparison.Ordinal)))];

    private void Answer(string path, string arguments)
    {
        // Die Pfade des nachgestellten Rechners sind Windows-Pfade, auch wenn der Test unter Linux läuft; dort
        // trennt Path.* nur am Schrägstrich und gäbe den ganzen Pfad als Namen zurück.
        var program = Path.GetFileNameWithoutExtension(path[(path.LastIndexOfAny(['\\', '/']) + 1)..]);
        if (!Entries.TryGetValue(program, out var entries) || !arguments.StartsWith("mcp ", StringComparison.Ordinal))
        {
            return;
        }

        var words = arguments.Split(' ');
        var changes = words[1] is "add" or "remove";
        var refused = false;
        if (changes && !Dead.Contains(program) && !Deaf.Contains(program) && !Failing.Contains(program))
        {
            refused = !Change(program, entries, words);
        }

        if (changes && Blinded.Contains(program))
        {
            Garbled.Add(program);
        }

        // Wie am 2026-12-13 an den echten CLIs abgelesen: Claude Code endet mit 1, wenn der Name vergeben ist,
        // und auch auf die Frage nach einem Namen, den es nicht gibt.
        var failed = changes && (refused || Failing.Contains(program) || Sloppy.Contains(program));
        var missing = !changes && program == "claude" && !entries.ContainsKey(words[2]);
        Host.ExitCodes[$"{path} {arguments}"] = failed || missing ? 1 : 0;
        if (changes && Lingering.Contains(program))
        {
            Host.Unfinished.Add($"{path} {arguments}");
        }

        Host.Answers[$"{path} {arguments}"] = changes
            ? Dead.Contains(program) || Mute.Contains(program) ? null : failed ? Refusal : "ok"
            : Garbled.Contains(program) ? "Segmentation fault" : Read(program, entries, words);
    }

    /// <returns>false: die CLI hat abgelehnt und nichts geändert.</returns>
    private static bool Change(string program, Dictionary<string, string?> entries, string[] words)
    {
        if (words[1] == "remove")
        {
            entries.Remove(words[2]);
            return true;
        }

        var (name, url) = program switch
        {
            "claude" => (words[6], words[7]),
            "codex" => (words[2], words[4]),
            "opencode" => (words[3], words[5]),
            _ => (words[2], words[3]),
        };

        // Claude Code lehnt einen vergebenen Namen ab; die anderen ersetzen.
        if (program == "claude" && entries.ContainsKey(name))
        {
            return false;
        }

        entries[name] = url;
        return true;
    }

    private string Read(string program, Dictionary<string, string?> entries, string[] words)
    {
        switch (program)
        {
            case "claude":
                var asked = words[2];
                if (!entries.TryGetValue(asked, out var url))
                {
                    return entries.Count == 0
                        ? $"No MCP server named \"{asked}\"."
                        : $"No MCP server named \"{asked}\". Configured servers: {string.Join(", ", entries.Keys)}";
                }

                return url is null
                    ? $"{asked}:\n  Scope: User config\n  Type: stdio\n  Command: node\n  Args: nichts.js\n"
                    : $"{asked}:\n  Scope: User config\n  Status: ✓ Connected\n  Type: http\n  URL: {url}\n  Headers:\n    X-Kopf: KOPFWERT\n";
            case "codex":
                return JsonSerializer.Serialize(entries.Select(entry => new Dictionary<string, object?>
                {
                    ["name"] = entry.Key,
                    ["enabled"] = !Off.Contains(entry.Key),
                    ["transport"] = entry.Value is null
                        ? new Dictionary<string, object?> { ["type"] = "stdio", ["command"] = "node" }
                        : new Dictionary<string, object?> { ["type"] = "streamable_http", ["url"] = entry.Value, ["http_headers"] = new Dictionary<string, string> { ["X-Kopf"] = "KOPFWERT" } },
                }));
            default:
                return "NAME  TYPE  STATUS  COMMAND/URL\n"
                    + string.Concat(entries.Select(entry => entry.Value is null
                        ? $"{entry.Key}  stdio  enabled  node nichts.js\n"
                        : $"{entry.Key}  http  enabled  {entry.Value}\n"));
        }
    }
}
