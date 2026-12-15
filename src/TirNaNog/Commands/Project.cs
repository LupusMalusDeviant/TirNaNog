using System.Text.Json;
using TirNaNog.Protocol;

namespace TirNaNog.Commands;

/// <summary>
/// Befehl project: die Projekte des Dienstes zeigen, einen Ordner als Projekt merken, ein Projekt aus der
/// Liste nehmen (Vertrag 0004). Schreibt nur in die übergebenen Writer, nie direkt auf die Console.
/// </summary>
internal static class Project
{
    public static ExitCode Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        var parsed = Arguments.Parse(args, [Remote.JsonSwitch], ["--name"], out var problem);
        if (parsed is null)
        {
            error.WriteLine($"project: {problem}");
            return ExitCode.Usage;
        }

        var json = parsed.Has(Remote.JsonSwitch);
        switch (parsed.Rest)
        {
            case ["ls"] when parsed.Value("--name") is null:
                return Remote.Call("project ls", Methods.ProjectList, null, json, output, error, projects => Show(projects, output));

            case ["add", var folder]:
                {
                    // Der Dienst hat einen anderen Arbeitsordner als der Aufrufer: der Ordner geht vollständig hinüber.
                    var parameters = RpcConnection.ToElement(
                        new ProjectAddParams(Path.GetFullPath(folder, Cli.Host.Cwd), parsed.Value("--name")),
                        ProtocolJson.Default.ProjectAddParams);
                    return Remote.Call(
                        "project add", Methods.ProjectAdd, parameters, json, output, error,
                        project => output.WriteLine(project.GetProperty("id").GetString()));
                }

            case ["rm", var projectId] when parsed.Value("--name") is null:
                {
                    var parameters = RpcConnection.ToElement(
                        new ProjectIdParams(projectId), ProtocolJson.Default.ProjectIdParams);
                    return Remote.Call(
                        "project rm", Methods.ProjectRemove, parameters, json, output, error,
                        _ => output.WriteLine($"{projectId}  entfernt; Ordner, Worktrees und Sitzungen bleiben"));
                }

            default:
                error.WriteLine("project: erwartet ls, add <ordner> [--name <text>] oder rm <projekt>");
                return ExitCode.Usage;
        }
    }

    private static void Show(JsonElement projects, TextWriter output)
    {
        if (projects.GetArrayLength() == 0)
        {
            output.WriteLine("Keine Projekte.");
            return;
        }

        var rows = new List<string[]> { (string[])["PROJEKT", "ZWEIG", "SITZUNGEN", "ORDNER"] };
        foreach (var project in projects.EnumerateArray())
        {
            rows.Add(
            [
                project.GetProperty("id").GetString() ?? string.Empty,
                Branch(project),
                project.GetProperty("sessions").GetInt32().ToString(System.Globalization.CultureInfo.InvariantCulture),
                (project.GetProperty("path").GetString() ?? string.Empty)
                    + (project.GetProperty("exists").GetBoolean() ? string.Empty : "  (fehlt)"),
            ]);
        }

        var widths = Enumerable.Range(0, 3).Select(column => rows.Max(row => row[column].Length)).ToArray();
        foreach (var row in rows)
        {
            output.WriteLine(
                $"{row[0].PadRight(widths[0])}  {row[1].PadRight(widths[1])}  {row[2].PadRight(widths[2])}  {row[3]}");
        }
    }

    /// <summary>
    /// Der Zweig, mit Stern bei ungesicherten Änderungen; ein Strich, wenn der Ordner kein Repo ist; ein
    /// Fragezeichen dahinter – oder allein –, wenn git zuletzt nicht geantwortet hat (Vertrag 0004, N53 f).
    /// </summary>
    internal static string Branch(JsonElement project)
    {
        // Ein älterer Dienst nennt das Feld nicht: dann hat git geantwortet (Vertrag 0004, N53 e).
        var unanswered = project.TryGetProperty("gitUnanswered", out var flag) && flag.ValueKind == JsonValueKind.True;
        if (!project.TryGetProperty("git", out var git) || git.ValueKind != JsonValueKind.Object)
        {
            return unanswered ? "?" : "-";
        }

        var name = git.GetProperty("branch").GetString() ?? git.GetProperty("head").GetString() ?? "?";
        var shown = git.GetProperty("dirty").GetBoolean() ? name + " *" : name;
        return unanswered ? shown + " ?" : shown;
    }
}
