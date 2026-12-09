using System.Text.Json;
using TirNaNog.Protocol;

namespace TirNaNog.Commands;

/// <summary>Befehl ls: die Sitzungen des Dienstes (session.list). Schreibt nur in die übergebenen Writer.</summary>
internal static class Ls
{
    public static ExitCode Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        var parsed = Arguments.Parse(args, ["--all", Remote.JsonSwitch], [], out var problem);
        if (parsed is null || parsed.Rest.Count > 0)
        {
            error.WriteLine($"ls: {problem ?? $"unerwartete Argumente: {string.Join(' ', parsed!.Rest)}"}");
            return ExitCode.Usage;
        }

        var parameters = RpcConnection.ToElement(
            new SessionListParams(parsed.Has("--all")), ProtocolJson.Default.SessionListParams);
        return Remote.Call(
            "ls", Methods.SessionList, parameters, parsed.Has(Remote.JsonSwitch), output, error, sessions => Show(sessions, output));
    }

    private static void Show(JsonElement sessions, TextWriter output)
    {
        if (sessions.GetArrayLength() == 0)
        {
            output.WriteLine("Keine Sitzungen.");
            return;
        }

        var rows = new List<string[]> { (string[])["SITZUNG", "ZUSTAND", "PROFIL", "TITEL"] };
        foreach (var session in sessions.EnumerateArray())
        {
            // Das Ausrufezeichen heißt: diese Sitzung wartet auf den Nutzer.
            var state = Text(session, "state") + (session.GetProperty("attention").GetBoolean() ? " !" : string.Empty);
            rows.Add([Text(session, "id"), state, Text(session, "profileId"), Text(session, "title")]);
        }

        var widths = Enumerable.Range(0, 3).Select(column => rows.Max(row => row[column].Length)).ToArray();
        foreach (var row in rows)
        {
            output.WriteLine(
                $"{row[0].PadRight(widths[0])}  {row[1].PadRight(widths[1])}  {row[2].PadRight(widths[2])}  {row[3]}");
        }
    }

    private static string Text(JsonElement session, string name) => session.GetProperty(name).GetString() ?? string.Empty;
}
