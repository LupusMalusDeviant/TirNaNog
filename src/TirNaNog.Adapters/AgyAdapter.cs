using System.Buffers;
using System.Text;
using System.Text.Json;
using TirNaNog.Core;

namespace TirNaNog.Adapters;

/// <summary>
/// AGY, Googles Antigravity CLI (Vertrag 0003, B3). Hooks nur für eine Sitzung kennt AGY nicht; es meldet
/// seinen Zustand selbst als OSC 7501 im Terminal. Die Kennung zum Fortsetzen liefert ein Titel-Befehl aus
/// einer Einstellungsdatei, die nur für diesen Start gilt.
/// </summary>
public sealed class AgyAdapter(IHost host) : CliAdapter("agy", "AGY", "agy", host, checkedMajor: 1)
{
    /// <summary>Name der Einstellungsdatei im Ordner der Sitzung.</summary>
    public const string SettingsFile = "agy-settings.json";

    /// <summary>Der Name, unter dem eine Zustandsmeldung aus dem Terminal-Strom als Signal ankommt.</summary>
    public const string StatusEvent = "osc7501";

    /// <summary>Der Name, unter dem der Titel-Befehl sich meldet.</summary>
    public const string TitleEvent = "title";

    /// <summary>Schaltet die Zustandsmeldungen ein, auch wenn das Terminal die Rückfrage nicht beantwortet.</summary>
    public const string StatusVariable = "AGY_CLI_OSC7501";

    public override HarnessCapabilities Capabilities { get; } = new(Signals: true, Resume: true, Usage: true, Skills: true, Mcp: true);

    /// <summary>AGY liest ~/.agents/skills; gleichnamige Skills unter ~/.gemini/config gewinnen.</summary>
    public override SkillReads Skills => SkillReads.Target;

    public override McpBinding? Mcp { get; } = new AgyMcp();

    /// <summary>
    /// Weder Paket noch eigener Befehl: der Hub führt für AGY nichts aus und nennt die Seite mit der
    /// Anleitung (Vertrag 0008, Befund zu Teil B, N4).
    /// </summary>
    public override HarnessUpkeep Upkeep => new(Program, [], null, null, "https://antigravity.google/docs/cli/install", []);

    public override UsageSource? Usage { get; } = new Quota();

    /// <summary>
    /// <c>agy usage --json</c> (Vertrag 0005, Regel 5): <c>command.data.groups[]</c> mit <c>name</c> und
    /// <c>buckets[]</c>, je <c>window</c> ("5h", "weekly"), <c>remaining_fraction</c> (0 bis 1) und
    /// <c>reset_time</c> (ISO; fehlt bei einem unbenutzten Fenster). Der Befehl fragt den Anbieter unter der
    /// Anmeldung der CLI, ohne Modell.
    /// </summary>
    private sealed class Quota : CommandUsage
    {
        public override IReadOnlyList<string> Arguments { get; } = ["usage", "--json"];

        public override UsageReading? Read(string output, out string? problem)
        {
            // Vor dem JSON kann eine Meldung der CLI stehen.
            var start = output.IndexOf('{', StringComparison.Ordinal);
            if (start < 0 || Payload.Parse(output[start..].Trim()) is not { } root)
            {
                problem = Trouble(output) ?? "agy usage hat nichts ausgegeben.";
                return null;
            }

            if (Payload.Text(root, "status") is { } status && status != "SUCCESS")
            {
                problem = Trouble(Payload.Text(root, "response")) ?? $"agy usage meldet {UsageRules.Name(status)}.";
                return null;
            }

            var windows = new List<UsageWindow>();
            foreach (var group in Payload.Items(Payload.Object(Payload.Object(root, "command"), "data"), "groups"))
            {
                var name = Payload.Text(group, "name");
                foreach (var bucket in Payload.Items(group, "buckets"))
                {
                    var id = Payload.Text(bucket, "window") switch
                    {
                        "5h" => UsageRules.FiveHours,
                        "weekly" => UsageRules.Week,
                        var other => other ?? Payload.Text(bucket, "id"),
                    };
                    var used = Payload.Number(bucket, "remaining_fraction") is { } remaining ? (1 - remaining) * 100 : (double?)null;
                    if (UsageRules.Window(id, used, Time(Payload.Text(bucket, "reset_time")), name) is { } found)
                    {
                        windows.Add(found);
                    }
                }
            }

            problem = windows.Count == 0 ? "agy usage nennt kein Zeitfenster." : null;
            return windows.Count == 0 ? null : new UsageReading(windows);
        }
    }

    /// <summary>
    /// AGY spricht nur Endpunkte mit der Gemini-API; keine Quelle auf diesem Rechner bietet sie (Vertrag 0004,
    /// B6). <see cref="CliAdapter.SourceApi"/> und <see cref="CliAdapter.Bind"/> bleiben deshalb leer.
    /// </summary>
    public override IReadOnlyList<string>? ModelArguments(string model) => ["--model", model];

    public override LaunchSpec BuildLaunch(LaunchRequest request) => Launch(request, [], null);

    public override LaunchSpec? BuildResume(Session ended, LaunchRequest request) =>
        Payload.IsId(ended.HarnessSessionId)
            ? Launch(request, ["--conversation", ended.HarnessSessionId!], ended.HarnessSessionId)
            : null;

    /// <summary>Was <see cref="Interpret"/> aus einer Nutzlast liest.</summary>
    public override IReadOnlyList<string> SignalFields { get; } =
        ["state", "msg", "kind", "conversation_id", "session_id", "tool_confirmation_pending"];

    public override StateChange? Interpret(Signal signal) => signal.Event switch
    {
        StatusEvent => Status(signal.Payload),
        TitleEvent => Title(signal.Payload),
        _ => null,
    };

    public override IStreamSignals CreateStreamSignals() => new StatusReports();

    /// <summary>Die Einstellungsdatei: nur der Titel-Befehl. Er gibt nichts aus, AGY behält seinen Titel.</summary>
    public static string Settings()
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteStartObject("title");
            writer.WriteString("type", "command");
            writer.WriteString("command", HookCommand(TitleEvent));
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static StateChange? Status(JsonElement? payload)
    {
        var message = Payload.Text(payload, "msg");
        return Payload.Text(payload, "state") switch
        {
            "working" => new StateChange(SessionState.Working, Payload.Clip(message)),
            "blocked" => new StateChange(SessionState.Blocked, Payload.Join(Payload.Text(payload, "kind"), message)),
            "done" => new StateChange(SessionState.Done),
            "error" => new StateChange(SessionState.Done, Payload.Clip(message)),
            "idle" => new StateChange(SessionState.Idle),
            _ => null,
        };
    }

    private static StateChange? Title(JsonElement? payload)
    {
        var id = Payload.Id(payload, "conversation_id") ?? Payload.Id(payload, "session_id");
        if (Payload.Flag(payload, "tool_confirmation_pending"))
        {
            // Ohne Detail: was genau gefragt ist, sagt der Terminal-Strom, und das soll hier nicht verloren gehen.
            return new StateChange(SessionState.Blocked, HarnessSessionId: id);
        }

        // Sonst sagt der Titel-Befehl nur, welche Unterhaltung läuft; den Zustand meldet der Terminal-Strom.
        return id is null ? null : new StateChange(null, HarnessSessionId: id);
    }

    private LaunchSpec Launch(LaunchRequest request, IReadOnlyList<string> conversation, string? harnessSessionId)
    {
        var spec = base.BuildLaunch(request);
        var environment = new Dictionary<string, string?>(spec.Environment, StringComparer.OrdinalIgnoreCase)
        {
            [StatusVariable] = "on",
        };
        return spec with
        {
            Arguments = [.. spec.Arguments, "--settings", Path.Combine(request.SessionDir, SettingsFile), .. conversation],
            Environment = environment,
            Files = [.. spec.Files, new LaunchFile(SettingsFile, Settings())],
            HarnessSessionId = harnessSessionId,
        };
    }

    /// <summary>
    /// Liest "Program Status": <c>ESC ] 7501 ; schlüssel=wert:schlüssel=wert</c>. <c>msg</c> und <c>title</c>
    /// sind Base64. Die Rückfrage <c>?</c> des Programms ist keine Meldung.
    /// </summary>
    private sealed class StatusReports : IStreamSignals
    {
        private readonly OscScanner _scanner = new(7501);
        private readonly List<(int Code, string Text)> _found = [];

        public IReadOnlyList<Signal> Read(ReadOnlySpan<byte> output)
        {
            _found.Clear();
            _scanner.Read(output, _found);
            if (_found.Count == 0)
            {
                return [];
            }

            var signals = new List<Signal>(_found.Count);
            foreach (var (_, text) in _found)
            {
                var fields = Fields(text);
                if (fields.Count > 0)
                {
                    signals.Add(new Signal(StatusEvent, Payload.From(fields)));
                }
            }

            return signals;
        }

        private static List<KeyValuePair<string, string>> Fields(string text)
        {
            var fields = new List<KeyValuePair<string, string>>();
            if (text.StartsWith('?'))
            {
                return fields;
            }

            foreach (var part in text.Split(':', StringSplitOptions.RemoveEmptyEntries))
            {
                var separator = part.IndexOf('=', StringComparison.Ordinal);
                if (separator < 1)
                {
                    continue;
                }

                var name = part[..separator];
                var value = part[(separator + 1)..];
                if (name is "msg" or "title")
                {
                    value = Decode(value);
                }

                if (!fields.Exists(f => f.Key == name))
                {
                    fields.Add(new(name, value));
                }
            }

            return fields;
        }

        private static string Decode(string base64)
        {
            var bytes = new byte[base64.Length];
            return Convert.TryFromBase64String(base64, bytes, out var written)
                ? Encoding.UTF8.GetString(bytes, 0, written)
                : base64;
        }
    }
}
