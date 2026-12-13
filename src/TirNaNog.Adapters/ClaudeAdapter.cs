using System.Buffers;
using System.Text;
using System.Text.Json;
using TirNaNog.Core;

namespace TirNaNog.Adapters;

/// <summary>
/// Claude Code (Vertrag 0003, B3): Hooks aus einer Einstellungsdatei, die nur für diesen Start gilt, und eine
/// Kennung, die der Hub vorgibt. Die Hooks des Nutzers bleiben daneben bestehen.
/// </summary>
public sealed class ClaudeAdapter(IHost host) : CliAdapter("claude", "Claude Code", "claude", host, checkedMajor: 2)
{
    /// <summary>Name der Einstellungsdatei im Ordner der Sitzung.</summary>
    public const string SettingsFile = "claude-settings.json";

    /// <summary>So lange darf ein Hook höchstens laufen, in Sekunden; danach macht Claude Code ohne ihn weiter.</summary>
    public const int HookTimeoutSeconds = 10;

    /// <summary>Die Ereignisse, für die der Hub einen Hook einträgt.</summary>
    public static IReadOnlyList<string> Events { get; } =
    [
        "SessionStart", "UserPromptSubmit", "PreToolUse", "PostToolUse", "PostToolUseFailure",
        "PermissionRequest", "Notification", "Stop", "StopFailure",
    ];

    public override HarnessCapabilities Capabilities { get; } = new(Signals: true, Resume: true, Usage: true, Skills: true, Mcp: true);

    /// <summary>Die führende Quelle: ~/.claude/skills.</summary>
    public override SkillReads Skills => SkillReads.Source;

    public override McpBinding? Mcp { get; } = new ClaudeMcp();

    /// <summary>
    /// Kein Paket: Claude Code kommt über seinen eigenen Installer. Aktualisieren kann es sich selbst
    /// (<c>claude update</c>); installieren und entfernen muss der Nutzer (Vertrag 0008, Befund zu Teil B, N4).
    /// </summary>
    public override HarnessUpkeep Upkeep => new(Program, [], ["update"], null, "https://claude.com/claude-code", []);

    /// <summary>Der Name, unter dem die Angaben der Statuszeile als Signal ankommen (Vertrag 0005, Regel 3).</summary>
    public const string StatusLineEvent = "statusline";

    /// <summary>Der Befehl der Statuszeile: ohne Pfad, wie die Hooks.</summary>
    public const string StatusLineCommand = "tirnanog statusline";

    /// <summary>Verlegt den Ordner mit den Einstellungen von Claude Code.</summary>
    public const string ConfigVariable = "CLAUDE_CONFIG_DIR";

    public override UsageSource? Usage { get; } = new StatusLine();

    /// <summary>
    /// Der feste Platzhalter für die Anmeldung an einer Quelle, die keine prüft (Vertrag 0004, B2). Kein
    /// Geheimnis: er sorgt nur dafür, dass Claude Code nicht die Anmeldung des Abos an die Quelle schickt.
    /// </summary>
    public const string SourceLogin = "tirnanog-lokal";

    /// <summary>
    /// Die Variablen, über die Claude Code ein Modell für Unteragenten und Nebenaufgaben wählt. Ohne sie
    /// ginge dafür eine Claude-Kennung an die Quelle (B2).
    /// </summary>
    public static IReadOnlyList<string> ModelVariables { get; } =
    [
        "ANTHROPIC_DEFAULT_OPUS_MODEL", "ANTHROPIC_DEFAULT_SONNET_MODEL", "ANTHROPIC_DEFAULT_HAIKU_MODEL",
        "ANTHROPIC_DEFAULT_FABLE_MODEL", "CLAUDE_CODE_SUBAGENT_MODEL", "CLAUDE_CODE_AUTO_MODE_MODEL",
    ];

    /// <summary>Die Variable, deren Wert Claude Code als <c>Authorization: Bearer</c> schickt.</summary>
    public const string LoginVariable = "ANTHROPIC_AUTH_TOKEN";

    public override string? SourceApi => SourceApis.Anthropic;

    /// <summary>
    /// Claude Code an einer Quelle (Vertrag 0004, B2, und Vertrag 0008, N58): die Adresse ohne <c>/v1</c>,
    /// denn den Pfad hängt Claude Code selbst an. Hat die Quelle eine Schlüsselvariable, bekommt
    /// <see cref="LoginVariable"/> beim Start deren Wert – hier steht nur ihr Name; sonst der Platzhalter.
    /// </summary>
    public override SourceBinding? Bind(SourceInfo source, string model)
    {
        if (!source.Apis.Contains(SourceApis.Anthropic) || source.AnthropicBase is not { } address)
        {
            return null;
        }

        var environment = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["ANTHROPIC_BASE_URL"] = address,
        };
        foreach (var name in ModelVariables)
        {
            environment[name] = model;
        }

        if (source.KeyVariable is not { } key)
        {
            environment[LoginVariable] = SourceLogin;
            return new SourceBinding(["--model", model], environment, []);
        }

        return new SourceBinding(["--model", model], environment, [])
        {
            Secrets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [LoginVariable] = key },
        };
    }

    public override string? BindProblem(SourceInfo source) =>
        source.Apis.Contains(SourceApis.Anthropic) && source.AnthropicBase is null
            ? $"{Name} hängt /v1/messages selbst an die Adresse: der Grundpfad der Quelle muss auf /v1 enden, er ist {source.BasePath}."
            : null;

    public override IReadOnlyList<string>? ModelArguments(string model) => ["--model", model];

    public override LaunchSpec BuildLaunch(LaunchRequest request)
    {
        var id = Guid.NewGuid().ToString("D");
        return Launch(request, ["--session-id", id], id);
    }

    public override LaunchSpec? BuildResume(Session ended, LaunchRequest request) =>
        Payload.IsUuid(ended.HarnessSessionId)
            ? Launch(request, ["--resume", ended.HarnessSessionId!], ended.HarnessSessionId)
            : null;

    /// <summary>Was <see cref="Interpret"/> und die Statuszeile (<see cref="Usage"/>) aus einer Nutzlast lesen.</summary>
    public override IReadOnlyList<string> SignalFields { get; } =
    [
        "session_id", "tool_name", "notification_type", "message", "error",
        "rate_limits.five_hour.used_percentage", "rate_limits.five_hour.resets_at",
        "rate_limits.seven_day.used_percentage", "rate_limits.seven_day.resets_at",
    ];

    public override StateChange? Interpret(Signal signal)
    {
        var payload = signal.Payload;
        return signal.Event switch
        {
            "SessionStart" => new StateChange(SessionState.Idle, HarnessSessionId: Payload.Uuid(payload, "session_id")),
            "UserPromptSubmit" => new StateChange(SessionState.Working),
            "PreToolUse" or "PostToolUse" or "PostToolUseFailure" =>
                new StateChange(SessionState.Working, Payload.Clip(Payload.Text(payload, "tool_name"))),
            "PermissionRequest" => new StateChange(SessionState.Blocked, Payload.Clip(Payload.Text(payload, "tool_name"))),
            "Notification" => Payload.Text(payload, "notification_type") switch
            {
                "permission_prompt" or "elicitation_dialog" or "agent_needs_input" =>
                    new StateChange(SessionState.Blocked, Payload.Clip(Payload.Text(payload, "message"))),

                // Rückfall nach einem Abbruch durch den Nutzer: der löst kein Stop aus.
                "idle_prompt" => new StateChange(SessionState.Done),
                _ => null,
            },
            "Stop" => new StateChange(SessionState.Done),
            "StopFailure" => new StateChange(SessionState.Done, Payload.Clip(Payload.Text(payload, "error"))),
            _ => null,
        };
    }

    /// <summary>
    /// Die Einstellungsdatei: der Schlüssel hooks, je Ereignis ein Aufruf von tirnanog signal, und auf Wunsch
    /// die Statuszeile des Hubs. Sonst nichts.
    /// </summary>
    public static string Settings(bool statusLine = false)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteStartObject("hooks");
            foreach (var name in Events)
            {
                writer.WriteStartArray(name);
                writer.WriteStartObject();
                writer.WriteStartArray("hooks");
                writer.WriteStartObject();
                writer.WriteString("type", "command");
                writer.WriteString("command", HookCommand(name));
                writer.WriteNumber("timeout", HookTimeoutSeconds);
                writer.WriteEndObject();
                writer.WriteEndArray();
                writer.WriteEndObject();
                writer.WriteEndArray();
            }

            writer.WriteEndObject();
            if (statusLine)
            {
                writer.WriteStartObject("statusLine");
                writer.WriteString("type", "command");
                writer.WriteString("command", StatusLineCommand);
                writer.WriteEndObject();
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>
    /// Die Statuszeile von Claude Code (Vertrag 0005, Befund): <c>rate_limits.five_hour</c> und
    /// <c>rate_limits.seven_day</c>, je <c>used_percentage</c> (0 bis 100) und <c>resets_at</c> (Unix-Sekunden).
    /// Die Angabe gibt es nur bei einem Abo und erst nach der ersten Antwort; jedes Fenster kann fehlen.
    /// </summary>
    private sealed class StatusLine : StatusLineUsage
    {
        public override IReadOnlyList<string> SettingsFiles(string home, string cwd, Func<string, string?> variable)
        {
            var config = variable(ConfigVariable) is { Length: > 0 } moved ? moved : Path.Combine(home, ".claude");
            return
            [
                Path.Combine(config, "settings.json"),
                Path.Combine(cwd, ".claude", "settings.json"),
                Path.Combine(cwd, ".claude", "settings.local.json"),
            ];
        }

        public override bool HasStatusLine(string settings) =>
            Payload.Parse(settings) is { } root && Payload.Object(root, "statusLine") is not null;

        public override UsageReading? Read(JsonElement? statusLine)
        {
            var limits = Payload.Object(statusLine, "rate_limits");
            var windows = new List<UsageWindow>(2);
            foreach (var (field, id) in new[] { ("five_hour", UsageRules.FiveHours), ("seven_day", UsageRules.Week) })
            {
                var window = Payload.Object(limits, field);
                if (UsageRules.Window(
                    id, Payload.Number(window, "used_percentage"), UsageRules.FromUnixSeconds(Payload.Number(window, "resets_at")))
                    is { } found)
                {
                    windows.Add(found);
                }
            }

            return windows.Count == 0 ? null : new UsageReading(windows);
        }
    }

    private LaunchSpec Launch(LaunchRequest request, IReadOnlyList<string> session, string? harnessSessionId)
    {
        var spec = base.BuildLaunch(request);
        return spec with
        {
            // --settings gilt nur für den einen Start und muss deshalb auch beim Fortsetzen wieder mit.
            Arguments = [.. spec.Arguments, "--settings", Path.Combine(request.SessionDir, SettingsFile), .. session],
            Files = [.. spec.Files, new LaunchFile(SettingsFile, Settings(request.StatusLine))],
            HarnessSessionId = harnessSessionId,
        };
    }
}
