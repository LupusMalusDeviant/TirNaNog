using TirNaNog.Protocol;

namespace TirNaNog.Commands;

/// <summary>Befehl new: startet eine Sitzung (session.create). Schreibt nur in die übergebenen Writer.</summary>
internal static class New
{
    // Ohne angehängtes Terminal gibt es keine Größe; die Oberfläche stellt beim Anhängen ihre eigene ein.
    private const int Cols = 120;
    private const int Rows = 30;

    private const string WorktreeSwitch = "--worktree";
    private const string WorktreeName = "--worktree-name";

    public static ExitCode Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        var parsed = Arguments.Parse(
            SplitWorktree(args), [Remote.JsonSwitch, WorktreeSwitch],
            ["--profile", "--cwd", "--title", "--project", WorktreeName], out var problem);
        if (parsed is null || parsed.Rest.Count > 0)
        {
            error.WriteLine($"new: {problem ?? $"unerwartete Argumente: {string.Join(' ', parsed!.Rest)}"}");
            return ExitCode.Usage;
        }

        if (string.IsNullOrWhiteSpace(parsed.Value("--profile")))
        {
            error.WriteLine("new: --profile <id> fehlt.");
            return ExitCode.Usage;
        }

        var project = parsed.Value("--project");
        var worktree = parsed.Has(WorktreeSwitch);
        if (worktree && string.IsNullOrWhiteSpace(project))
        {
            error.WriteLine("new: --worktree braucht --project <id>.");
            return ExitCode.Usage;
        }

        if (worktree && parsed.Value("--cwd") is not null)
        {
            error.WriteLine("new: --worktree und --cwd schließen sich aus; die Sitzung startet im neuen Worktree.");
            return ExitCode.Usage;
        }

        // Der Dienst hat einen anderen Arbeitsordner als der Aufrufer: der Ordner geht vollständig hinüber.
        // Mit --project und ohne --cwd bestimmt der Dienst den Ordner: den des Projekts oder des Worktrees.
        var cwd = parsed.Value("--cwd") is { } folder
            ? Path.GetFullPath(folder, Cli.Host.Cwd)
            : project is null ? Path.GetFullPath(".", Cli.Host.Cwd) : string.Empty;
        var parameters = RpcConnection.ToElement(
            new SessionCreateParams(
                parsed.Value("--profile")!, cwd, Cols, Rows, parsed.Value("--title"), project,
                worktree ? new WorktreeChoice(parsed.Value(WorktreeName)) : null),
            ProtocolJson.Default.SessionCreateParams);
        return Remote.Call(
            "new", Methods.SessionCreate, parameters, parsed.Has(Remote.JsonSwitch), output, error,
            session => output.WriteLine(session.GetProperty("id").GetString()));
    }

    /// <summary>
    /// <c>--worktree</c> darf einen Namen haben oder allein stehen. Für die Zerlegung wird ein folgender
    /// Name zu einem eigenen Wert; was mit zwei Strichen beginnt, ist die nächste Option.
    /// </summary>
    private static List<string> SplitWorktree(IReadOnlyList<string> args)
    {
        var result = new List<string>(args.Count + 1);
        for (var i = 0; i < args.Count; i++)
        {
            result.Add(args[i]);
            if (args[i] == "--")
            {
                result.AddRange(args.Skip(i + 1));
                break;
            }

            if (args[i] == WorktreeSwitch && i + 1 < args.Count && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
            {
                result.Add(WorktreeName);
            }
        }

        return result;
    }
}
