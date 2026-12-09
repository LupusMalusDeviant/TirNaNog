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

    public override HarnessCapabilities Capabilities { get; } = new(Signals: true, Resume: true, Usage: false);

    public override LaunchSpec BuildLaunch(LaunchRequest request)
    {
        var spec = base.BuildLaunch(request);
        return spec with { Arguments = [.. spec.Arguments, .. Switches()] };
    }

    public override LaunchSpec? BuildResume(Session ended, LaunchRequest request)
    {
        if (!Payload.IsUuid(ended.HarnessSessionId))
        {
            return null;
        }

        var spec = base.BuildLaunch(request);
        return spec with
        {
            // Der Unterbefehl steht vorn, die Schalter des ersten Starts müssen wieder mit.
            Arguments = [.. spec.Arguments, "resume", ended.HarnessSessionId!, .. Switches()],
            HarnessSessionId = ended.HarnessSessionId,
        };
    }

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
