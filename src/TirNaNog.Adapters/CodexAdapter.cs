using TirNaNog.Core;

namespace TirNaNog.Adapters;

/// <summary>
/// Codex (Vertrag 0003, B3): Hooks als Schalter dieses einen Starts, dazu die Meldungen, die Codex selbst
/// als OSC 9 in das Terminal schreibt. Codex führt die Hooks erst aus, wenn der Nutzer ihnen in Codex'
/// eigenem Dialog vertraut hat (Entscheidung E1 a); der Hub umgeht das nicht.
/// </summary>
public sealed class CodexAdapter(IHost host) : CliAdapter("codex", "Codex", "codex", host, checkedMajor: 0)
{
    /// <summary>Der Name, unter dem eine Meldung aus dem Terminal-Strom als Signal ankommt.</summary>
    public const string NotificationEvent = "osc9";

    /// <summary>So lange darf ein Hook höchstens laufen, in Sekunden.</summary>
    public const int HookTimeoutSeconds = 10;

    /// <summary>Die Ereignisse, für die der Hub einen Hook mitgibt.</summary>
    public static IReadOnlyList<string> Events { get; } =
        ["SessionStart", "UserPromptSubmit", "PreToolUse", "PostToolUse", "PermissionRequest", "Stop", "Interrupt"];

    /// <summary>So beginnen die Meldungen, mit denen Codex auf den Nutzer wartet.</summary>
    private static readonly string[] WaitingPrefixes =
        ["Approval requested", "Codex wants to", "Plan mode prompt", "Question"];

    public override HarnessCapabilities Capabilities { get; } = new(Signals: true, Resume: true, Usage: true, Skills: true, Mcp: true);

    /// <summary>Codex liest ~/.agents/skills (und seinen eigenen Ordner unter CODEX_HOME).</summary>
    public override SkillReads Skills => SkillReads.Target;

    public override McpBinding? Mcp { get; } = new CodexMcp();

    /// <summary>
    /// Paket bei npm, dazu der eigene Befehl <c>codex update</c>; einen zum Entfernen nennt der Hilfetext
    /// nicht (Vertrag 0008, Befund zu Teil B).
    /// </summary>
    public override HarnessUpkeep Upkeep => new(
        Program, [new DescribedWay(MaintenanceWays.Npm, "@openai/codex")], ["update"], null, "https://github.com/openai/codex", []);

    /// <summary>
    /// Die Taste „Ende". Codex puffert schnell getippten Text als Einfügen und liest ein Enter danach als
    /// Zeilenwechsel; für 4729 Zeichen dauert das hier 2,7 Sekunden, in denen es nichts ausgibt. Eine Taste,
    /// die weder Zeichen noch Enter ist, lässt es den Puffer sofort übernehmen und hebt die Sperre auf
    /// (<c>flush_before_modified_input</c> und <c>clear_window_after_non_char</c> in <c>chat_composer.rs</c>).
    /// Weil die Tasten der Reihe nach gelesen werden, hängt das Absenden damit nicht mehr von der Zeit ab.
    /// </summary>
    public override string? BeforeSubmit => "\u001b[F";

    /// <summary>Verlegt den Ordner, in dem Codex seine Daten hält.</summary>
    public const string HomeVariable = "CODEX_HOME";

    public override UsageSource? Usage { get; } = new Rollouts();

    /// <summary>
    /// Die Sitzungsdateien von Codex (Vertrag 0005, Regel 4): Zeilen vom Typ <c>event_msg</c> mit
    /// <c>payload.type = "token_count"</c> tragen <c>rate_limits.primary</c> und <c>.secondary</c>, je
    /// <c>used_percent</c>, <c>window_minutes</c> und <c>resets_at</c> (Unix-Sekunden). Das Format ist nirgends
    /// zugesagt; was nicht passt, wird überlesen.
    /// </summary>
    private sealed class Rollouts : FileUsage
    {
        public override string Pattern => "rollout-*.jsonl";

        public override string Folder(string home, Func<string, string?> variable) =>
            Path.Combine(variable(HomeVariable) is { Length: > 0 } moved ? moved : Path.Combine(home, ".codex"), "sessions");

        public override UsageReading? Read(string tail)
        {
            // Von hinten: die letzte Zeile mit Limits gilt. Beginnt der Ausschnitt mitten in einer Zeile,
            // ist die erste kein JSON und fällt von selbst weg.
            var lines = tail.Split('\n');
            for (var i = lines.Length - 1; i >= 0; i--)
            {
                var line = lines[i];
                if (!line.Contains("\"token_count\"", StringComparison.Ordinal)
                    || Payload.Parse(line) is not { } entry
                    || Payload.Text(entry, "type") != "event_msg"
                    || Payload.Object(entry, "payload") is not { } payload
                    || Payload.Text(payload, "type") != "token_count"
                    || Payload.Object(payload, "rate_limits") is not { } limits)
                {
                    continue;
                }

                var windows = new List<UsageWindow>(2);
                foreach (var field in (string[])["primary", "secondary"])
                {
                    var window = Payload.Object(limits, field);
                    if (Payload.Number(window, "window_minutes") is { } minutes and > 0 and < 1_000_000
                        && UsageRules.Window(
                            UsageRules.WindowId((int)minutes),
                            Payload.Number(window, "used_percent"),
                            UsageRules.FromUnixSeconds(Payload.Number(window, "resets_at"))) is { } found)
                    {
                        windows.Add(found);
                    }
                }

                if (windows.Count > 0)
                {
                    return new UsageReading(
                        windows, UsageRules.Name(Payload.Text(limits, "plan_type")), Time(Payload.Text(entry, "timestamp")));
                }
            }

            return null;
        }
    }

    /// <summary>Der Name des Anbieters, den der Hub Codex für eine Quelle mitgibt.</summary>
    public const string ProviderId = "tirnanog";

    /// <summary>Der Port, an dem Codex ein Ollama von sich aus erwartet.</summary>
    public const int OllamaPort = 11434;

    public override string? SourceApi => SourceApis.OpenAiResponses;

    /// <summary>
    /// Codex spricht nur die Responses-API (Vertrag 0004, B1 und B4). Ein Ollama an der Standardadresse geht
    /// über Codex' eigenen Schalter; jede andere Quelle über einen Anbieter, der nur für diesen Start gilt.
    /// Dessen Adresse steht immer dabei, weil er sonst auf die von OpenAI zurückfiele.
    /// </summary>
    public override SourceBinding? Bind(SourceInfo source, string model)
    {
        if (!source.Apis.Contains(SourceApis.OpenAiResponses))
        {
            return null;
        }

        if (source.Kind == "ollama" && source.Endpoint.Port == OllamaPort)
        {
            return new SourceBinding(["--oss", "--local-provider", "ollama", "-m", model], ProfileRules.NoEnvironment, []);
        }

        // Der Schlüssel (Vertrag 0008, N60): Codex bekommt nur den Namen der Variable und liest sie selbst.
        IReadOnlyList<string> key = source.KeyVariable is { } name
            ? ["-c", $"model_providers.{ProviderId}.env_key='{name}'"]
            : [];
        return new SourceBinding(
            [
                "-c", $"model_providers.{ProviderId}.name='Tir na nOg'",
                "-c", $"model_providers.{ProviderId}.base_url='{source.OpenAiBase}'",
                "-c", $"model_providers.{ProviderId}.wire_api='responses'",
                .. key,
                "-c", $"model_provider='{ProviderId}'",
                "-m", model,
            ],
            ProfileRules.NoEnvironment,
            [])
        {
            ReadsKeyVariable = source.KeyVariable is not null,
        };
    }

    public override IReadOnlyList<string>? ModelArguments(string model) => ["-m", model];

    public override LaunchSpec BuildLaunch(LaunchRequest request)
    {
        var spec = Start(request);
        return spec with { Arguments = [.. spec.Arguments, .. Switches(), .. Extra(request)] };
    }

    public override LaunchSpec? BuildResume(Session ended, LaunchRequest request)
    {
        if (!Payload.IsUuid(ended.HarnessSessionId))
        {
            return null;
        }

        var spec = Start(request);
        return spec with
        {
            // Der Unterbefehl steht vorn, die Schalter des ersten Starts müssen wieder mit.
            Arguments = [.. spec.Arguments, "resume", ended.HarnessSessionId!, .. Switches(), .. Extra(request)],
            HarnessSessionId = ended.HarnessSessionId,
        };
    }

    /// <summary>Was <see cref="Interpret"/> aus einer Nutzlast liest.</summary>
    public override IReadOnlyList<string> SignalFields { get; } = ["session_id", "tool_name", "text"];

    public override StateChange? Interpret(Signal signal)
    {
        var payload = signal.Payload;
        return signal.Event switch
        {
            // Kommt erst mit der ersten Eingabe, nicht schon beim Start des Programms.
            "SessionStart" => new StateChange(SessionState.Idle, HarnessSessionId: Payload.Uuid(payload, "session_id")),
            "UserPromptSubmit" => new StateChange(SessionState.Working),
            "PreToolUse" or "PostToolUse" =>
                new StateChange(SessionState.Working, Payload.Clip(Payload.Text(payload, "tool_name"))),
            "PermissionRequest" => new StateChange(SessionState.Blocked, Payload.Clip(Payload.Text(payload, "tool_name"))),
            "Stop" => new StateChange(SessionState.Done),
            "Interrupt" => new StateChange(SessionState.Idle),
            NotificationEvent => Waiting(Payload.Text(payload, "text")),
            _ => null,
        };
    }

    public override IStreamSignals CreateStreamSignals() => new Notifications();

    /// <summary>
    /// Die Schalter jedes Starts. <c>--no-daemon</c>, weil der gemeinsame Hintergrunddienst von Codex Umgebung
    /// und Schalter der einzelnen Sitzung nicht übernimmt. Die Werte sind TOML mit einfachen Anführungszeichen,
    /// damit sie jede Shell unverändert durchreicht. <c>notify</c> bleibt unberührt.
    /// </summary>
    public static IReadOnlyList<string> Switches()
    {
        var switches = new List<string> { "--no-daemon" };
        foreach (var name in Events)
        {
            switches.Add("-c");
            switches.Add(
                $"hooks.{name}=[{{hooks=[{{type='command',command='{HookCommand(name)}',timeout={HookTimeoutSeconds}}}]}}]");
        }

        // Codex meldet Rückfragen und Plan-Freigaben nur als Meldung im Terminal; die soll immer kommen,
        // nicht nur, wenn das Terminal den Fokus verloren hat.
        switches.AddRange(
        [
            "-c", "tui.notifications=true",
            "-c", "tui.notification_method='osc9'",
            "-c", "tui.notification_condition='always'",
        ]);
        return switches;
    }

    private static StateChange? Waiting(string? text)
    {
        if (text is null)
        {
            return null;
        }

        foreach (var prefix in WaitingPrefixes)
        {
            if (text.StartsWith(prefix, StringComparison.Ordinal))
            {
                return new StateChange(SessionState.Blocked, Payload.Clip(text));
            }
        }

        return null;
    }

    /// <summary>Reicht jede OSC-9-Meldung als Signal weiter; was sie bedeutet, sagt <see cref="Interpret"/>.</summary>
    private sealed class Notifications : IStreamSignals
    {
        private readonly OscScanner _scanner = new(9);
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
                signals.Add(new Signal(NotificationEvent, Payload.From([new("text", text)])));
            }

            return signals;
        }
    }
}
