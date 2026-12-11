using System.Text.Json;
using TirNaNog.Core;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für den Befehl <c>cli ls|add|forget</c> gegen Vertrag 0008, Teil A. Der Dienst läuft mit Attrappen;
/// die CLI „beispiel" ist erfunden, und auf dem Rechner der Tests ist nur installiert, was der Test nennt.
/// </summary>
public sealed class ClisCommandTests
{
    private const string Beispiel = """
        {
          "schema": 1,
          "id": "beispiel",
          "name": "Beispiel-CLI",
          "homepage": "https://beispiel.example/cli",
          "program": "beispiel",
          "launch": { "arguments": ["chat"] },
          "resume": { "arguments": ["chat", "--continue"] }
        }
        """;

    private static FakeHost HostWithBeispiel() =>
        new FakeHost().Install("claude", "2.1.340 (Claude Code)").Install("beispiel", "Beispiel-CLI 3.14.1");

    private static string Write(HubFixture hub, string text, string name = "beispiel.json")
    {
        var path = Path.Combine(hub.DataDir, name);
        File.WriteAllText(path, text);
        return path;
    }

    private static string[] Lines(string output) =>
        output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    [Fact]
    public void The_help_names_the_cli_commands()
    {
        Cli.Usage.ShouldContain("tirnanog cli ls | add <datei> | forget <cli> | enable <cli> | disable <cli>");
    }

    [Theory]
    [InlineData("cli")]
    [InlineData("cli", "gibts-nicht")]
    [InlineData("cli", "ls", "zu-viel")]
    [InlineData("cli", "add")]
    [InlineData("cli", "add", "a.json", "b.json")]
    [InlineData("cli", "forget")]
    [InlineData("cli", "forget", "a", "b")]
    [InlineData("cli", "enable")]
    [InlineData("cli", "disable")]
    [InlineData("cli", "enable", "a", "b")]
    [InlineData("cli", "disable", "a", "b")]
    [InlineData("cli", "ls", "--unbekannt")]
    public async Task Wrong_calls_exit_with_usage_and_reach_no_service(params string[] args)
    {
        var (code, output, error) = await CliRunner.RunAsync(CliRunner.HostWithoutService(), args);

        code.ShouldBe(ExitCode.Usage);
        output.ShouldBeEmpty();
        error.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task Ls_shows_the_built_in_clis_with_origin_and_version()
    {
        await using var hub = new HubFixture();

        var (code, output, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "cli", "ls");

        code.ShouldBe(ExitCode.Ok);
        var lines = Lines(output);
        lines[0].ShouldStartWith("CLI");
        lines[0].ShouldContain("HERKUNFT");
        var claude = lines.Single(line => line.StartsWith("claude ", StringComparison.Ordinal));
        claude.ShouldContain("eingebaut");
        claude.ShouldContain("ja");
        claude.ShouldContain("2.1.340");
        lines.Single(line => line.StartsWith("codex ", StringComparison.Ordinal)).ShouldContain("nicht installiert");
    }

    [Fact]
    public async Task Add_takes_a_description_from_a_file_and_names_the_profile_to_start()
    {
        await using var hub = new HubFixture(host: HostWithBeispiel());
        Write(hub, Beispiel);

        // Der Pfad gilt ab dem Ordner, in dem der Befehl aufgerufen wurde.
        var (code, output, error) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "cli", "add", "beispiel.json");

        error.ShouldBeEmpty();
        code.ShouldBe(ExitCode.Ok);
        var lines = Lines(output);
        lines[0].ShouldBe("beispiel  aufgenommen: Beispiel-CLI, Fassung 3.14.1");
        lines[1].ShouldBe("Starten mit: tirnanog new --profile beispiel-eigen");

        var (_, list, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "cli", "ls");
        var row = Lines(list).Single(line => line.StartsWith("beispiel ", StringComparison.Ordinal));
        row.ShouldContain("eigen");
        row.ShouldContain("3.14.1");
        row.ShouldEndWith("Beispiel-CLI");
    }

    [Fact]
    public async Task Add_says_when_the_program_is_not_on_this_machine()
    {
        await using var hub = new HubFixture();
        var file = Write(hub, Beispiel);

        var (code, output, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "cli", "add", file);

        code.ShouldBe(ExitCode.Ok);
        output.Trim().ShouldBe("beispiel  aufgenommen: Beispiel-CLI. Das Programm ist auf diesem Rechner nicht zu finden.");
        hub.Host.Queries.ShouldNotContain(query => query.Path.Contains("beispiel", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Add_with_json_prints_the_answer_of_the_service()
    {
        await using var hub = new HubFixture(host: HostWithBeispiel());
        var file = Write(hub, Beispiel);

        var (code, output, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "cli", "add", file, "--json");

        code.ShouldBe(ExitCode.Ok);
        using var harness = JsonDocument.Parse(output);
        harness.RootElement.GetProperty("id").GetString().ShouldBe("beispiel");
        harness.RootElement.GetProperty("origin").GetString().ShouldBe("own");
        harness.RootElement.GetProperty("enabled").GetBoolean().ShouldBeTrue();
        harness.RootElement.GetProperty("homepage").GetString().ShouldBe("https://beispiel.example/cli");
        harness.RootElement.GetProperty("capabilities").GetProperty("resume").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task A_description_with_a_headless_switch_is_refused_and_not_kept()
    {
        await using var hub = new HubFixture(host: HostWithBeispiel());
        var file = Write(hub, Beispiel.Replace("\"chat\"]", "\"chat\", \"--print\"]", StringComparison.Ordinal));

        var (code, output, error) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "cli", "add", file);

        code.ShouldBe(ExitCode.Failed);
        output.ShouldBeEmpty();
        error.ShouldContain("launch.arguments");
        error.ShouldContain("--print");
        var (_, list, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "cli", "ls");
        Lines(list).ShouldNotContain(line => line.StartsWith("beispiel", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_file_that_is_missing_or_too_large_never_reaches_the_service()
    {
        var host = CliRunner.HostWithoutService();
        var folder = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        var large = Path.Combine(folder, "gross.json");
        File.WriteAllText(large, new string(' ', HarnessDescriptionRules.MaxBytes + 1));

        var missing = await CliRunner.RunAsync(host, "cli", "add", Path.Combine(folder, "fehlt.json"));
        var tooLarge = await CliRunner.RunAsync(host, "cli", "add", large);

        missing.Code.ShouldBe(ExitCode.Failed);
        missing.Err.ShouldContain("gibt es nicht");
        tooLarge.Code.ShouldBe(ExitCode.Failed);
        tooLarge.Err.ShouldContain("64 KiB");
    }

    [Fact]
    public async Task Forget_takes_an_own_description_out_again()
    {
        await using var hub = new HubFixture(host: HostWithBeispiel());
        var file = Write(hub, Beispiel);
        await CliRunner.RunAsync(CliRunner.HostFor(hub), "cli", "add", file);

        var (code, output, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "cli", "forget", "beispiel");

        code.ShouldBe(ExitCode.Ok);
        output.Trim().ShouldBe("beispiel  vergessen; das Programm ist noch auf dem Rechner");
        var (_, list, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "cli", "ls");
        Lines(list).ShouldNotContain(line => line.StartsWith("beispiel", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("claude", "eingebaut")]
    [InlineData("gibts-nicht", "kennt der Hub nicht")]
    public async Task Forget_refuses_what_is_no_own_description(string harnessId, string expected)
    {
        await using var hub = new HubFixture();

        var (code, output, error) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "cli", "forget", harnessId);

        code.ShouldBe(ExitCode.Failed);
        output.ShouldBeEmpty();
        error.ShouldContain(expected);
    }

    [Fact]
    public async Task Disable_and_enable_switch_a_cli_and_ls_shows_it()
    {
        await using var hub = new HubFixture();

        var off = await CliRunner.RunAsync(CliRunner.HostFor(hub), "cli", "disable", "claude");
        var (_, list, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "cli", "ls");
        var (_, profiles, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "profile", "ls");
        var on = await CliRunner.RunAsync(CliRunner.HostFor(hub), "cli", "enable", "claude");
        var (_, after, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "cli", "ls");

        off.Code.ShouldBe(ExitCode.Ok);
        off.Out.Trim().ShouldBe("claude  abgeschaltet; laufende Sitzungen laufen weiter, das Programm bleibt auf dem Rechner");
        var row = Lines(list).Single(line => line.StartsWith("claude ", StringComparison.Ordinal));
        // Fassung, Weg und neueste Fassung: von einer abgeschalteten CLI weiß der Dienst nichts davon.
        row.Split(' ', StringSplitOptions.RemoveEmptyEntries).ShouldBe(["claude", "eingebaut", "nein", "-", "-", "-", "Claude", "Code"]);
        Lines(profiles).Single(line => line.StartsWith("claude-abo ", StringComparison.Ordinal)).ShouldContain("abgeschaltet");
        on.Code.ShouldBe(ExitCode.Ok);
        on.Out.Trim().ShouldBe("claude  angeschaltet");
        Lines(after).Single(line => line.StartsWith("claude ", StringComparison.Ordinal)).ShouldContain("2.1.340");
    }

    [Fact]
    public async Task Disable_with_json_prints_the_cli_as_the_service_sees_it()
    {
        await using var hub = new HubFixture();

        var (code, output, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "cli", "disable", "claude", "--json");

        code.ShouldBe(ExitCode.Ok);
        using var harness = JsonDocument.Parse(output);
        harness.RootElement.GetProperty("id").GetString().ShouldBe("claude");
        harness.RootElement.GetProperty("enabled").GetBoolean().ShouldBeFalse();
        harness.RootElement.GetProperty("installed").GetBoolean().ShouldBeFalse();
    }

    [Theory]
    [InlineData("enable")]
    [InlineData("disable")]
    public async Task Switching_a_cli_the_hub_does_not_know_fails(string command)
    {
        await using var hub = new HubFixture();

        var (code, output, error) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "cli", command, "gibts-nicht");

        code.ShouldBe(ExitCode.Failed);
        output.ShouldBeEmpty();
        error.ShouldContain("kennt der Hub nicht");
    }

    [Fact]
    public async Task A_cli_with_an_invalid_description_is_listed_with_the_reason()
    {
        var dataDir = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        Directory.CreateDirectory(Path.Combine(dataDir, "clis"));
        File.WriteAllText(
            Path.Combine(dataDir, "clis", "kaputt.json"),
            """{ "schema": 1, "id": "kaputt", "name": "Kaputte CLI", "program": "kaputt", "launch": { "arguments": ["--yolo"] } }""");
        await using var hub = new HubFixture(dataDir);

        var (code, output, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "cli", "ls");

        code.ShouldBe(ExitCode.Ok);
        var row = Lines(output).Single(line => line.StartsWith("kaputt ", StringComparison.Ordinal));
        row.ShouldContain("Katalog");
        row.ShouldContain("ungültig");
        row.ShouldContain("Kaputte CLI  (launch.arguments: --yolo");
    }
}
