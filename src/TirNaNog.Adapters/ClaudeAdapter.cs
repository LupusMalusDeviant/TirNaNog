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

    public override HarnessCapabilities Capabilities { get; } = new(Signals: true, Resume: true, Usage: false);

    public override LaunchSpec BuildLaunch(LaunchRequest request)
    {
        var id = Guid.NewGuid().ToString("D");
        return Launch(request, ["--session-id", id], id);
    }

    public override LaunchSpec? BuildResume(Session ended, LaunchRequest request) =>
        Payload.IsUuid(ended.HarnessSessionId)
            ? Launch(request, ["--resume", ended.HarnessSessionId!], ended.HarnessSessionId)
            : null;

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

    /// <summary>Die Einstellungsdatei: nur der Schlüssel hooks, je Ereignis ein Aufruf von tirnanog signal.</summary>
    public static string Settings()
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
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private LaunchSpec Launch(LaunchRequest request, IReadOnlyList<string> session, string? harnessSessionId)
    {
        var spec = base.BuildLaunch(request);
        return spec with
        {
            // --settings gilt nur für den einen Start und muss deshalb auch beim Fortsetzen wieder mit.
            Arguments = [.. spec.Arguments, "--settings", Path.Combine(request.SessionDir, SettingsFile), .. session],
            Files = [new LaunchFile(SettingsFile, Settings())],
            HarnessSessionId = harnessSessionId,
        };
    }
}
