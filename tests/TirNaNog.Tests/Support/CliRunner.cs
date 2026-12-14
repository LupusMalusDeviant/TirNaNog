namespace TirNaNog.Tests.Support;

/// <summary>Ruft die Befehlszeile so auf, wie das Programm es tut, nur mit einer Umgebung aus dem Test.</summary>
internal static class CliRunner
{
    /// <summary>
    /// Die Umgebung eines Aufrufs gegen den Dienst der Vorrichtung; der Dienst wird nie selbst gestartet.
    /// <c>signal</c> und <c>statusline</c> geben im Programm nach einer halben und einer ganzen Sekunde
    /// stillschweigend auf; auf einem vollen Rechner sah ein Test dann nur, dass nichts geschah. Hier haben sie
    /// die Zeit eines Aufrufs, der antworten muss (Plan 0006, Punkt 45). Wer die Frist selbst prüft, nimmt
    /// <see cref="CliHost.HookBudget"/> wieder heraus.
    /// </summary>
    public static CliHost HostFor(HubFixture hub) => new()
    {
        PipeName = hub.Options.PipeName,
        DataDir = hub.DataDir,
        Cwd = hub.DataDir,
        Stop = TestContext.Current.CancellationToken,
        HookBudget = Limits.Answer,
    };

    /// <summary>Eine Umgebung, in der auf der Pipe niemand antwortet.</summary>
    public static CliHost HostWithoutService() => new()
    {
        PipeName = HubFixture.NewPipeName(),
        DataDir = Path.Combine(Path.GetTempPath(), "tirnanog-test-gibt-es-nicht"),
        Cwd = Path.GetTempPath(),
        Stop = TestContext.Current.CancellationToken,
    };

    public static Task<(ExitCode Code, string Out, string Err)> RunAsync(CliHost host, params string[] args) =>
        Task.Run(
            () =>
            {
                using var output = new StringWriter();
                using var error = new StringWriter();
                var code = Cli.Run(args, output, error, host);
                return (code, output.ToString(), error.ToString());
            },
            TestContext.Current.CancellationToken);
}
