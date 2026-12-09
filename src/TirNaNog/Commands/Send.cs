using TirNaNog.Protocol;

namespace TirNaNog.Commands;

/// <summary>Befehl send: tippt Text in eine Sitzung (session.sendText). Schreibt nur in die übergebenen Writer.</summary>
internal static class Send
{
    public static ExitCode Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        var parsed = Arguments.Parse(args, ["--no-submit", Remote.JsonSwitch], [], out var problem);
        if (parsed is null || parsed.Rest.Count != 2)
        {
            error.WriteLine($"send: {problem ?? "erwartet <sitzung> <text>; Text mit Leerzeichen gehört in Anführungszeichen"}");
            return ExitCode.Usage;
        }

        var parameters = RpcConnection.ToElement(
            new SessionSendTextParams(parsed.Rest[0], parsed.Rest[1], Submit: !parsed.Has("--no-submit")),
            ProtocolJson.Default.SessionSendTextParams);

        // Wie beim Tippen gibt es bei Erfolg nichts zu sagen.
        return Remote.Call(
            "send", Methods.SessionSendText, parameters, parsed.Has(Remote.JsonSwitch), output, error, _ => { });
    }
}
