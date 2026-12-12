using System.Text.Json;
using TirNaNog.Protocol;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für den Befehl <c>source ls|start|stop</c> gegen Vertrag 0004. Der Dienst läuft mit Attrappen; was
/// die Quellen antworten, gibt der Test vor.
/// </summary>
public sealed class SourceCommandTests
{
    private const string Local = "http://127.0.0.1:11434";

    private static string Program(HubFixture hub)
    {
        var path = Path.Combine(hub.DataDir, "quelle.exe");
        File.WriteAllText(path, string.Empty);
        return path;
    }

    [Fact]
    public void The_help_names_the_source_commands()
    {
        Cli.Usage.ShouldContain("tirnanog source ls | start <quelle> | stop <quelle>");
    }

    [Theory]
    [InlineData("source")]
    [InlineData("source", "gibts-nicht")]
    [InlineData("source", "ls", "zu-viel")]
    [InlineData("source", "start")]
    [InlineData("source", "stop")]
    [InlineData("source", "start", "a", "b")]
    [InlineData("source", "add", "ollama")]
    [InlineData("source", "ls", "--unbekannt")]
    public async Task Wrong_calls_exit_with_usage_and_reach_no_service(params string[] args)
    {
        var (code, output, error) = await CliRunner.RunAsync(CliRunner.HostWithoutService(), args);

        code.ShouldBe(ExitCode.Usage);
        output.ShouldBeEmpty();
        error.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task Without_sources_ls_says_so()
    {
        await using var hub = new HubFixture();

        var (code, output, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "source", "ls");

        code.ShouldBe(ExitCode.Ok);
        output.Trim().ShouldBe("Keine Quellen.");
    }

    [Fact]
    public async Task Ls_shows_the_current_state_of_each_source_even_as_the_first_call()
    {
        // Die Befehlszeile ist hier der einzige Client: der Dienst fragt die Quellen für sie neu.
        await using var hub = new HubFixture();
        hub.Hub.Sources.Add(new SourceAddParams("ollama", "Ollama", Local));
        hub.Hub.Sources.Add(new SourceAddParams("strata", "Strata", "http://127.0.0.1:8787"));
        hub.Probe.Ollama(Local);
        hub.Processes.Ports[8787] = "node";

        var (code, output, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "source", "ls");

        code.ShouldBe(ExitCode.Ok);
        var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        lines.Length.ShouldBe(3);
        // Die Spalte SCHLÜSSEL kam mit Vertrag 0009; Quellen dieser Arten haben nie einen Schlüssel.
        lines[0].ShouldBe("QUELLE  ART     ZUSTAND  MODELLE  SCHLÜSSEL  ADRESSE");
        lines[1].ShouldBe("ollama  ollama  running  2        -          http://127.0.0.1:11434");
        lines[2].ShouldBe("strata  strata  stopped  0        -          http://127.0.0.1:8787  (antwortet nicht; Port 8787 hält node)");
    }

    [Fact]
    public async Task Start_and_stop_say_what_happened_and_ls_marks_what_the_hub_started()
    {
        await using var hub = new HubFixture();
        hub.Hub.Sources.Add(new SourceAddParams("ollama", "Ollama", Local, Program(hub), ["serve"]));
        var host = CliRunner.HostFor(hub);

        var started = await CliRunner.RunAsync(host, "source", "start", "ollama");
        var listed = await CliRunner.RunAsync(host, "source", "ls");
        var stopped = await CliRunner.RunAsync(host, "source", "stop", "ollama");

        started.Code.ShouldBe(ExitCode.Ok);
        started.Out.Trim().ShouldBe("ollama  startet; den Stand zeigt: tirnanog source ls");
        listed.Out.ShouldContain("starting *");
        stopped.Code.ShouldBe(ExitCode.Ok);
        stopped.Out.Trim().ShouldBe("ollama  gestoppt");
        hub.Processes.Terminated.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Json_gives_the_raw_answer_of_the_service()
    {
        await using var hub = new HubFixture();
        hub.Hub.Sources.Add(new SourceAddParams("ollama", "Ollama", Local, Program(hub), ["serve"]));

        var (code, output, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "source", "start", "ollama", "--json");

        code.ShouldBe(ExitCode.Ok);
        using var source = JsonDocument.Parse(output);
        source.RootElement.GetProperty("id").GetString().ShouldBe("ollama");
        source.RootElement.GetProperty("state").GetString().ShouldBe("starting");
        source.RootElement.GetProperty("managed").GetBoolean().ShouldBeTrue();
        source.RootElement.GetProperty("toolCalls").GetBoolean().ShouldBeTrue();
        source.RootElement.GetProperty("apis").GetArrayLength().ShouldBe(3);
    }

    [Fact]
    public async Task What_the_service_refuses_fails_with_its_reason()
    {
        await using var hub = new HubFixture();
        hub.Hub.Sources.Add(new SourceAddParams("ollama", "Ollama", Local));
        hub.Probe.Ollama(Local);
        var host = CliRunner.HostFor(hub);

        var stop = await CliRunner.RunAsync(host, "source", "stop", "ollama");
        var start = await CliRunner.RunAsync(host, "source", "start", "ollama");
        var unknown = await CliRunner.RunAsync(host, "source", "start", "fehlt");

        stop.Code.ShouldBe(ExitCode.Failed);
        stop.Out.ShouldBeEmpty();
        stop.Err.ShouldContain("nicht gestartet");
        start.Code.ShouldBe(ExitCode.Failed);
        start.Err.ShouldContain("kein Programm");
        unknown.Code.ShouldBe(ExitCode.Failed);
        unknown.Err.ShouldContain("Quelle unbekannt: fehlt");
        hub.Processes.Started.ShouldBeEmpty();
    }
}
