using TirNaNog.Protocol;

namespace TirNaNog.Commands;

/// <summary>Befehl new: startet eine Sitzung (session.create). Schreibt nur in die übergebenen Writer.</summary>
internal static class New
{
    // Ohne angehängtes Terminal gibt es keine Größe; die Oberfläche stellt beim Anhängen ihre eigene ein.
    private const int Cols = 120;
    private const int Rows = 30;

    public static ExitCode Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        var parsed = Arguments.Parse(args, [Remote.JsonSwitch], ["--profile", "--cwd", "--title"], out var problem);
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

        // Der Dienst hat einen anderen Arbeitsordner als der Aufrufer: der Ordner geht vollständig hinüber.
        var cwd = Path.GetFullPath(parsed.Value("--cwd") ?? ".", Cli.Host.Cwd);
        var parameters = RpcConnection.ToElement(
            new SessionCreateParams(parsed.Value("--profile")!, cwd, Cols, Rows, parsed.Value("--title")),
            ProtocolJson.Default.SessionCreateParams);
        return Remote.Call(
            "new", Methods.SessionCreate, parameters, parsed.Has(Remote.JsonSwitch), output, error,
            session => output.WriteLine(session.GetProperty("id").GetString()));
    }
}
