using System.Buffers;
using System.Globalization;
using System.Text.Json;
using TirNaNog.Core;

namespace TirNaNog.Adapters;

/// <summary>
/// OpenCode (Vertrag 0003, B3): die Kennung der Sitzung gibt der Hub vor, die Ereignisse kommen vom
/// Hintergrunddienst von OpenCode auf diesem Rechner (Entscheidung E2 a). Der Adapter beschreibt nur, wo
/// dessen Anmeldedatei liegt und was seine Meldungen bedeuten; lesen und verbinden tut der Dienst.
/// </summary>
public sealed class OpenCodeAdapter(IHost host) : CliAdapter("opencode", "OpenCode", "opencode", host, checkedMajor: 2)
{
    /// <summary>Die Ereignisse, die der Dienst beim Server bestellt.</summary>
    public static IReadOnlyList<string> Events { get; } =
    [
        "session.created",
        "session.execution.started", "session.execution.succeeded", "session.execution.failed",
        "session.execution.interrupted",
        "permission.asked", "permission.replied",
        "form.created", "form.replied", "form.cancelled",
    ];

    private const string Crockford = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    private static readonly SearchValues<char> Base62 =
        SearchValues.Create("0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz");

    public override HarnessCapabilities Capabilities { get; } = new(Signals: true, Resume: true, Usage: false, Skills: true, Mcp: true);

    /// <summary>OpenCode liest die Quelle selbst und dazu ~/.agents/skills.</summary>
    public override SkillReads Skills => SkillReads.Both;

    public override McpBinding? Mcp { get; } = new OpenCodeMcp();

    /// <summary>
    /// Paket bei npm, dazu die eigenen Befehle <c>opencode upgrade</c> und <c>opencode uninstall</c>. Den
    /// Schalter <c>--force</c>, den der Hilfetext zum Entfernen anbietet, hängt der Hub nie an (Vertrag 0008,
    /// Befund zu Teil B, N3 und N5).
    /// </summary>
    public override HarnessUpkeep Upkeep => new(
        Program, [new DescribedWay(MaintenanceWays.Npm, "@opencode/cli")], ["upgrade"], ["uninstall"], "https://opencode.ai", []);

    public override EventFeed Feed { get; } = new ServiceFeed();

    /// <summary>Der Name des Anbieters, den der Hub OpenCode für eine Quelle mitgibt.</summary>
    public const string ProviderId = "tirnanog";

    /// <summary>Die Variable, über die OpenCode eine Konfiguration nur für diesen Start bekommt.</summary>
    public const string ConfigVariable = "OPENCODE_CONFIG_CONTENT";

    public override string? SourceApi => SourceApis.OpenAiChat;

    /// <summary>
    /// OpenCode an einer Quelle (Vertrag 0004, B5): nur mit <c>--standalone</c>, sonst griffe die
    /// Konfiguration nicht und die Sitzung liefe still mit der des Nutzers. Die Konfiguration kommt über die
    /// Umgebung, nicht als Datei, weil eine <c>opencode.json</c> im Projekt eine Datei überstimmte. Sie
    /// lässt nur den einen Anbieter zu, damit die Sitzung nicht auf einen bezahlten wechseln kann.
    /// </summary>
    public override SourceBinding? Bind(SourceInfo source, string model) =>
        source.Apis.Contains(SourceApis.OpenAiChat)
            ? new SourceBinding(
                ["--standalone"],
                new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { [ConfigVariable] = Config(source, model) },
                [])
            {
                ReadsKeyVariable = source.KeyVariable is not null,
            }
            : null;

    /// <summary>Die Konfiguration für einen Start an einer Quelle: ein Anbieter, ein Modell, sonst nichts.</summary>
    public static string Config(SourceInfo source, string model)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteStartArray("enabled_providers");
            writer.WriteStringValue(ProviderId);
            writer.WriteEndArray();
            writer.WriteString("model", $"{ProviderId}/{model}");
            writer.WriteString("small_model", $"{ProviderId}/{model}");
            writer.WriteStartObject("provider");
            writer.WriteStartObject(ProviderId);
            writer.WriteString("npm", "@ai-sdk/openai-compatible");
            writer.WriteString("name", "Tír na nÓg: " + source.Kind);
            writer.WriteStartObject("options");
            writer.WriteString("baseURL", source.OpenAiBase);
            if (source.KeyVariable is { } key)
            {
                // Nur der Name (Vertrag 0008, N61): OpenCode setzt den Wert selbst ein, wenn es die Konfiguration liest.
                writer.WriteString("apiKey", $"{{env:{key}}}");
            }

            writer.WriteEndObject();
            writer.WriteStartObject("models");
            writer.WriteStartObject(model);
            writer.WriteString("name", model);
            writer.WriteEndObject();
            writer.WriteEndObject();
            writer.WriteEndObject();
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    public override LaunchSpec BuildLaunch(LaunchRequest request) => Launch(request, SessionIdFor(request.SessionId));

    public override LaunchSpec? BuildResume(Session ended, LaunchRequest request) =>
        IsSessionId(ended.HarnessSessionId) ? Launch(request, ended.HarnessSessionId!) : null;

    /// <summary>Was <see cref="Interpret"/> und der Ereignisstrom (<see cref="Feed"/>) aus einer Nutzlast lesen.</summary>
    public override IReadOnlyList<string> SignalFields { get; } =
    [
        "type", "data.sessionID", "data.parentID", "data.action", "data.resources",
        "data.form.sessionID", "data.form.title", "data.error.message",
    ];

    public override StateChange? Interpret(Signal signal)
    {
        var data = Payload.Object(signal.Payload, "data");
        return signal.Event switch
        {
            "session.execution.started" => new StateChange(SessionState.Working),
            "permission.asked" => new StateChange(
                SessionState.Blocked, Payload.Join(Payload.Text(data, "action"), Payload.FirstOf(data, "resources"))),
            "form.created" => new StateChange(
                SessionState.Blocked, Payload.Clip(Payload.Text(Payload.Object(data, "form"), "title"))),
            "permission.replied" or "form.replied" or "form.cancelled" => new StateChange(SessionState.Working),
            "session.execution.succeeded" => new StateChange(SessionState.Done),
            "session.execution.failed" => new StateChange(
                SessionState.Done, Payload.Clip(Payload.Text(Payload.Object(data, "error"), "message"))),
            "session.execution.interrupted" => new StateChange(SessionState.Idle),
            _ => null,
        };
    }

    /// <summary>
    /// Die Kennung für OpenCode, aus der Kennung der Sitzung im Hub gebaut und in der Form, die OpenCode
    /// selbst vergibt: <c>ses_</c>, zwölf Hex-Zeichen Zeit, vierzehn Zeichen Zufall. So sortiert OpenCode die
    /// Sitzung dort ein, wo sie zeitlich hingehört.
    /// </summary>
    public static string SessionIdFor(string hubSessionId)
    {
        if (!Ulid.IsValid(hubSessionId))
        {
            throw new ArgumentException("Keine Sitzungskennung des Hubs.", nameof(hubSessionId));
        }

        long milliseconds = 0;
        foreach (var c in hubSessionId.AsSpan(0, 10))
        {
            milliseconds = (milliseconds << 5) | (uint)Crockford.IndexOf(c, StringComparison.Ordinal);
        }

        // Wie OpenCode: Millisekunden mal 4096 (Platz für einen Zähler), davon die unteren 48 Bit.
        var time = unchecked((ulong)milliseconds * 0x1000) & 0xFFFF_FFFF_FFFF;
        return string.Create(CultureInfo.InvariantCulture, $"ses_{time:x12}{hubSessionId[12..]}");
    }

    public static bool IsSessionId(string? text) =>
        text is { Length: > 4 and <= 64 }
        && text.StartsWith("ses_", StringComparison.Ordinal)
        && text.AsSpan(4).IndexOfAnyExcept(Base62) < 0;

    private LaunchSpec Launch(LaunchRequest request, string sessionId)
    {
        var spec = base.BuildLaunch(request);
        return spec with
        {
            // Gibt es die Sitzung, setzt OpenCode sie fort; sonst legt es sie mit dieser Kennung an.
            Arguments = [.. spec.Arguments, "--session", sessionId, request.Cwd],
            HarnessSessionId = sessionId,
        };
    }

    private sealed class ServiceFeed : EventFeed
    {
        public override string RegistrationFile { get; } = Path.Combine(".local", "state", "opencode", "service.json");

        public override FeedEndpoint? Locate(string registration)
        {
            var file = Payload.Parse(registration);
            if (Payload.Text(file, "url") is not { } url || !Uri.TryCreate(url, UriKind.Absolute, out var server))
            {
                return null;
            }

            var events = new Uri(server, "/api/event?types=" + string.Join(',', Events));
            return new FeedEndpoint(events, "opencode", Payload.Text(file, "password"));
        }

        public override FeedEvent? Read(string message)
        {
            var envelope = Payload.Parse(message);
            if (Payload.Text(envelope, "type") is not { } type || !Events.Contains(type))
            {
                return null;
            }

            var data = Payload.Object(envelope, "data");
            var session = Payload.Text(data, "sessionID") ?? Payload.Text(Payload.Object(data, "form"), "sessionID");
            if (!IsSessionId(session))
            {
                return null;
            }

            if (type == "session.created")
            {
                var parent = Payload.Text(data, "parentID");
                return IsSessionId(parent) ? new FeedEvent(session!, parent, null, OwnOnly: false) : null;
            }

            // Anfang und Ende eines Zuges gelten nur für die Sitzung selbst: ist eine Unter-Sitzung fertig,
            // arbeitet die, die sie gestartet hat, noch. Rückfragen dagegen landen beim Nutzer, egal woher.
            var ownOnly = type.StartsWith("session.execution.", StringComparison.Ordinal);
            return new FeedEvent(session!, null, new Signal(type, envelope), ownOnly);
        }
    }
}
