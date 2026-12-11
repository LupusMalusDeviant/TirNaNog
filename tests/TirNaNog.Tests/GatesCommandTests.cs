using System.Text.Json;
using System.Text.RegularExpressions;
using TirNaNog.Core;
using TirNaNog.Protocol;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für den Befehl <c>gates</c> und die Spalte <c>GATE</c> in <c>ls</c> gegen Vertrag 0007. Der Dienst
/// läuft mit Attrappen; die Meldung kommt so an, wie Brokkr sie über <c>tirnanog signal</c> schickt.
/// </summary>
public sealed partial class GatesCommandTests
{
    private const string Deny =
        """{"gate":"codex-gate","decision":"deny","reason":"Für abc123 liegt kein Codex-Review vor.","way":"git-hook","subject":"git push origin main"}""";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Die Zellen einer Zeile der Tabelle: getrennt durch mindestens zwei Leerzeichen.</summary>
    private static string[] Cells(string line) => Gap().Split(line.Trim());

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex Gap();

    private static string[] Lines(string output) =>
        output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>Die Befehlszeile mit der Uhr des Dienstes, damit das Alter feststeht.</summary>
    private static CliHost HostFor(HubFixture hub) => CliRunner.HostFor(hub) with { Time = hub.Time };

    /// <summary>Die Umgebung, wie eine Sitzung des Hubs sie hat; so ruft ein Hook tirnanog signal auf.</summary>
    private static async Task ReportAsync(HubFixture hub, Session session, string payload)
    {
        var start = hub.Ptys.Started.Single(p => p.Start.Environment["TIRNANOG_SESSION"] == session.Id).Start;
        var environment = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["TIRNANOG_SESSION"] = session.Id,
            ["TIRNANOG_TOKEN"] = start.Environment["TIRNANOG_TOKEN"],
        };
        var host = CliRunner.HostFor(hub) with
        {
            GetVariable = environment.GetValueOrDefault,
            Input = new StringReader(payload),
            InputRedirected = true,
        };
        var (code, output, _) = await CliRunner.RunAsync(host, "signal", "--event", GateRules.Event);

        // Vertrag 0007, B2: die Meldung endet immer mit 0 und schreibt nichts.
        code.ShouldBe(ExitCode.Ok);
        output.ShouldBeEmpty();
    }

    [Fact]
    public void The_help_names_the_command_and_what_clear_does()
    {
        Cli.Usage.ShouldContain("tirnanog gates [<sitzung>] [--clear <gate>]");
        Cli.Usage.ShouldNotContain("Beschreibung folgt");
    }

    [Theory]
    [InlineData("gates", "eine", "zwei")]
    [InlineData("gates", "--unbekannt")]
    [InlineData("gates", "--clear")]
    [InlineData("gates", "--clear", "codex-gate")]
    [InlineData("gates", "sitzung", "--clear", "Codex Gate")]
    public async Task Wrong_arguments_are_a_usage_error_before_any_call(params string[] args)
    {
        var (code, output, error) = await CliRunner.RunAsync(CliRunner.HostWithoutService(), args);

        code.ShouldBe(ExitCode.Usage);
        output.ShouldBeEmpty();
        error.ShouldStartWith("gates: ");
    }

    [Fact]
    public async Task Without_blocks_it_says_so()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        await hub.CreateAsync(client);

        var (code, output, _) = await CliRunner.RunAsync(HostFor(hub), "gates");

        code.ShouldBe(ExitCode.Ok);
        output.Trim().ShouldBe("Kein Gate sperrt.");
    }

    [Fact]
    public async Task A_block_reported_through_the_signal_command_shows_with_session_gate_answer_age_and_reason()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);
        await ReportAsync(hub, session, Deny);
        hub.Time.Advance(TimeSpan.FromMinutes(5));

        var (code, output, _) = await CliRunner.RunAsync(HostFor(hub), "gates");

        code.ShouldBe(ExitCode.Ok);
        var lines = Lines(output);
        lines.Length.ShouldBe(2);
        Cells(lines[0]).ShouldBe(["SITZUNG", "GATE", "ANTWORT", "ALTER", "GRUND"]);
        Cells(lines[1]).ShouldBe(
            [session.Id, "codex-gate", "abgewiesen", "5 min", "Für abc123 liegt kein Codex-Review vor. (git push origin main)"]);
    }

    [Fact]
    public async Task With_a_session_it_shows_only_the_blocks_of_that_one()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var one = await hub.CreateAsync(client);
        var other = await hub.CreateAsync(client);
        await ReportAsync(hub, one, Deny);
        await ReportAsync(hub, other, """{"gate":"policy-guard","decision":"ask","reason":"Python-Datei","way":"cli-hook"}""");

        var (code, output, _) = await CliRunner.RunAsync(HostFor(hub), "gates", other.Id);

        code.ShouldBe(ExitCode.Ok);
        var lines = Lines(output);
        lines.Length.ShouldBe(2);
        Cells(lines[1]).ShouldBe([other.Id, "policy-guard", "fragt nach", "gerade eben", "Python-Datei"]);
    }

    [Fact]
    public async Task Clear_takes_the_block_away_and_shows_what_is_left()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);
        await ReportAsync(hub, session, Deny);

        var (code, output, _) = await CliRunner.RunAsync(HostFor(hub), "gates", session.Id, "--clear", "codex-gate");

        code.ShouldBe(ExitCode.Ok);
        output.Trim().ShouldBe("Kein Gate sperrt.");
        (await client.GetSessionAsync(session.Id, Cancel)).Gates.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_unknown_session_fails_and_names_the_reason()
    {
        await using var hub = new HubFixture();

        var (code, _, error) = await CliRunner.RunAsync(HostFor(hub), "gates", "gibt-es-nicht");

        code.ShouldBe(ExitCode.Failed);
        error.ShouldStartWith("gates: ");
    }

    [Fact]
    public async Task With_json_it_prints_the_answer_of_the_service()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);
        await ReportAsync(hub, session, Deny);

        var (code, output, _) = await CliRunner.RunAsync(HostFor(hub), "gates", session.Id, "--json");

        code.ShouldBe(ExitCode.Ok);
        using var document = JsonDocument.Parse(output);
        document.RootElement.GetProperty("gates")[0].GetProperty("gate").GetString().ShouldBe("codex-gate");
    }

    [Fact]
    public async Task Ls_names_the_gates_that_block_and_a_dash_where_none_does()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var free = await hub.CreateAsync(client);
        var blocked = await hub.CreateAsync(client);
        await ReportAsync(hub, blocked, Deny);
        await ReportAsync(hub, blocked, """{"gate":"verify-gate","decision":"deny","reason":"Der Prüfbefehl lief nicht.","way":"cli-hook"}""");

        var (code, output, _) = await CliRunner.RunAsync(HostFor(hub), "ls");

        code.ShouldBe(ExitCode.Ok);
        var lines = Lines(output);
        Cells(lines[0]).ShouldBe(["SITZUNG", "ZUSTAND", "PROFIL", "GATE", "TITEL"]);
        Cells(lines.Single(line => line.StartsWith(free.Id, StringComparison.Ordinal)))[3].ShouldBe("-");
        Cells(lines.Single(line => line.StartsWith(blocked.Id, StringComparison.Ordinal)))[3].ShouldBe("verify-gate,codex-gate");
    }
}
