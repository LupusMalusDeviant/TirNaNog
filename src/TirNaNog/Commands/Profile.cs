using System.Text.Json;
using TirNaNog.Protocol;

namespace TirNaNog.Commands;

/// <summary>
/// Befehl profile: die Profile des Dienstes zeigen, mit dem, worüber sie laufen (Vertrag 0004). Anlegen und
/// Ändern geht in Meilenstein 1 nur in der Oberfläche. Schreibt nur in die übergebenen Writer, nie direkt
/// auf die Console.
/// </summary>
internal static class Profile
{
    public static ExitCode Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        var parsed = Arguments.Parse(args, [Remote.JsonSwitch], [], out var problem);
        if (parsed is null)
        {
            error.WriteLine($"profile: {problem}");
            return ExitCode.Usage;
        }

        if (parsed.Rest is not ["ls"])
        {
            error.WriteLine("profile: erwartet ls");
            return ExitCode.Usage;
        }

        return Remote.Call(
            "profile ls", Methods.ProfileList, null, parsed.Has(Remote.JsonSwitch), output, error,
            profiles => Show(profiles, output));
    }

    private static void Show(JsonElement profiles, TextWriter output)
    {
        var rows = new List<string[]> { (string[])["PROFIL", "CLI", "LÄUFT ÜBER", "QUELLE", "MODELL", "START"] };
        foreach (var profile in profiles.EnumerateArray())
        {
            var startable = profile.GetProperty("startable").GetBoolean();
            rows.Add(
            [
                Text(profile, "id"),
                Text(profile, "harnessId"),
                Billing(Text(profile, "billing")),
                Text(profile, "sourceId") is { Length: > 0 } source ? source : "-",
                Text(profile, "model") is { Length: > 0 } model ? model : "-",
                startable ? "bereit" : "nein: " + Text(profile, "reason"),
            ]);
        }

        var widths = Enumerable.Range(0, 5).Select(column => rows.Max(row => row[column].Length)).ToArray();
        foreach (var row in rows)
        {
            output.WriteLine(
                $"{row[0].PadRight(widths[0])}  {row[1].PadRight(widths[1])}  {row[2].PadRight(widths[2])}  "
                + $"{row[3].PadRight(widths[3])}  {row[4].PadRight(widths[4])}  {row[5]}");
        }
    }

    /// <summary>Dieselben Worte wie in der Oberfläche (Vertrag 0004, Abschnitt Oberfläche).</summary>
    private static string Billing(string billing) => billing switch
    {
        "subscription" => "dein Abo",
        "local" => "lokal",
        "remote" => "über die Quelle ins Netz",
        "unknown" => "eigene Anmeldung der CLI",
        _ => billing,
    };

    private static string Text(JsonElement profile, string name) =>
        profile.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
}
