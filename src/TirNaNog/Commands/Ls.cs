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

        // GATE nennt die Hausregeln, die in der Sitzung gerade sperren (Vertrag 0007); mehr sagt: tirnanog gates.
        var rows = new List<string[]> { (string[])["SITZUNG", "ZUSTAND", "PROFIL", "GATE", "TITEL"] };
        foreach (var session in sessions.EnumerateArray())
        {
            // Das Ausrufezeichen heißt: diese Sitzung wartet auf den Nutzer.
            var state = Text(session, "state") + (session.GetProperty("attention").GetBoolean() ? " !" : string.Empty);
            // Eine Verwaltungssitzung (Vertrag 0008, Regel 9) hat kein Profil.
            var profile = Text(session, "profileId") is { Length: > 0 } id ? id : "-";
            rows.Add([Text(session, "id"), state, profile, Gates.Names(session), Text(session, "title")]);
        }

        var widths = Enumerable.Range(0, 4).Select(column => rows.Max(row => row[column].Length)).ToArray();
        foreach (var row in rows)
        {
            output.WriteLine(
                string.Join("  ", row.Take(widths.Length).Select((cell, column) => cell.PadRight(widths[column]))) + "  " + row[^1]);
        }
    }

    private static string Text(JsonElement session, string name) => session.GetProperty(name).GetString() ?? string.Empty;
}
