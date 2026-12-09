using TirNaNog.Protocol;

namespace TirNaNog.Commands;

/// <summary>Befehl stop: beendet eine Sitzung (session.stop). Schreibt nur in die übergebenen Writer.</summary>
internal static class Stop
{
    public static ExitCode Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        var parsed = Arguments.Parse(args, ["--kill", Remote.JsonSwitch], [], out var problem);
        if (parsed is null || parsed.Rest.Count != 1)
        {
            error.WriteLine($"stop: {problem ?? "erwartet genau eine <sitzung>"}");
            return ExitCode.Usage;
        }

        var parameters = RpcConnection.ToElement(
            new SessionStopParams(parsed.Rest[0], parsed.Has("--kill") ? StopMode.Kill : StopMode.Graceful),
            ProtocolJson.Default.SessionStopParams);
        return Remote.Call(
            "stop", Methods.SessionStop, parameters, parsed.Has(Remote.JsonSwitch), output, error,
            session => output.WriteLine($"{session.GetProperty("id").GetString()}  {session.GetProperty("state").GetString()}"));
    }
}
