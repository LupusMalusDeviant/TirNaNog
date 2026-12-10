using System.Text.Json;
using System.Text.RegularExpressions;
using TirNaNog.Core;
using TirNaNog.Protocol;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für den Befehl <c>skills</c> gegen Vertrag 0006. Der Dienst läuft mit Attrappen; Quelle und Ziel sind
/// Wegwerf-Ordner im Datenordner des Tests.
/// </summary>
public sealed partial class SkillsCommandTests
{
    private static string Head(string name) => $"---\nname: {name}\ndescription: Macht etwas.\n---\n\n# {name}\n";

    /// <summary>Die Zellen einer Zeile der Tabelle: getrennt durch mindestens zwei Leerzeichen.</summary>
    private static string[] Cells(string line) => Gap().Split(line.Trim());

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex Gap();

    private static string[] Lines(string output) =>
        output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static HubFixture Hub(params string[] skills)
    {
        var hub = new HubFixture(host: new FakeHost()
            .Install("claude", "2.1.340 (Claude Code)")
            .Install("codex", "codex-cli 0.175.0")
            .Install("opencode", "2.2.5")
            .Install("powershell", "5.1"));
        Directory.CreateDirectory(hub.Options.SkillSource!);
        foreach (var name in skills)
        {
            Skill(hub, name);
        }

        return hub;
    }

    private static void Skill(HubFixture hub, string name, string? skillFile = null)
    {
        var dir = Path.Combine(hub.Options.SkillSource!, name);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, SkillRules.SkillFileName), skillFile ?? Head(name));
    }

    private static string Laid(HubFixture hub, string name) => Path.Combine(hub.Options.SkillTarget!, name, SkillRules.SkillFileName);

    /// <summary>Ein Aufruf an einer Tastatur, an der der Nutzer diese Zeile tippt.</summary>
    private static CliHost Keyboard(HubFixture hub, string typed) =>
        CliRunner.HostFor(hub) with { Input = new StringReader(typed + "\n"), InputRedirected = false };

    /// <summary>Ein Aufruf ohne Terminal: aus einem Skript oder einer Leitung.</summary>
    private static CliHost Piped(HubFixture hub) =>
        CliRunner.HostFor(hub) with { Input = new StringReader("j\n"), InputRedirected = true };

    [Fact]
    public void The_help_names_the_command_and_its_parts()
    {
        Cli.Usage.ShouldContain("tirnanog skills [sync");
        Cli.Usage.ShouldContain("exclude <name>");
        Cli.Usage.ShouldNotContain("Beschreibung folgt");
    }

    [Theory]
    [InlineData("skills", "zu-viel")]
    [InlineData("skills", "--unbekannt")]
    [InlineData("skills", "exclude")]
    [InlineData("skills", "--yes")]
    [InlineData("skills", "--only", "x")]
    [InlineData("skills", "exclude", "x", "--force", "x")]
    [InlineData("skills", "sync", "--only")]
    [InlineData("skills", "sync", "--json")]
    public async Task Wrong_calls_exit_with_usage_and_reach_no_service(params string[] args)
    {
        var (code, output, error) = await CliRunner.RunAsync(CliRunner.HostWithoutService(), args);

        code.ShouldBe(ExitCode.Usage);
        output.ShouldBeEmpty();
        error.ShouldStartWith("skills");
    }

    [Fact]
    public async Task Without_a_service_the_command_fails_and_says_how_to_start_one()
    {
        var (code, output, error) = await CliRunner.RunAsync(CliRunner.HostWithoutService(), "skills");

        code.ShouldBe(ExitCode.Failed);
        output.ShouldBeEmpty();
        error.ShouldContain("tirnanog serve");
    }

    // ---- Zeigen -----------------------------------------------------------------------------------

    [Fact]
    public async Task The_table_names_state_action_files_and_hints_of_each_skill()
    {
        await using var hub = Hub("eins");
        Skill(hub, "fragt", Head("fragt") + "Frag mit AskUserQuestion.\n");
        Skill(hub, "kopflos", "# Nur Text\n");

        var (code, output, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "skills");

        code.ShouldBe(ExitCode.Ok);
        var lines = Lines(output);
        Cells(lines[0]).ShouldBe(["SKILL", "STAND", "AKTION", "DATEIEN", "HINWEISE"]);
        Cells(lines[1]).ShouldBe(["eins", "fehlt im Ziel", "kopieren", "1", "-"]);
        Cells(lines[2]).ShouldBe(["fragt", "fehlt im Ziel", "kopieren", "1", "Werkzeuge von Claude Code"]);
        Cells(lines[3]).Take(4).ShouldBe(["kopflos", "taugt nicht", "Konflikt", "1"]);
        lines[3].ShouldContain("keinen Kopf");
    }

    [Fact]
    public async Task Below_the_table_stand_both_folders_and_which_cli_reads_from_where()
    {
        await using var hub = Hub("eins");

        var (_, output, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "skills");

        var lines = Lines(output);
        lines.ShouldContain($"Quelle: {hub.Options.SkillSource}");
        lines.ShouldContain($"Ziel:   {hub.Options.SkillTarget}");
        lines.Single(l => l.StartsWith("Aus der Quelle liest:", StringComparison.Ordinal)).ShouldEndWith("claude, opencode");
        lines.Single(l => l.StartsWith("Aus dem Ziel liest:", StringComparison.Ordinal)).ShouldEndWith("codex, opencode");
        lines[^1].ShouldBe("Schreiben nach Rückfrage: tirnanog skills sync");
    }

    [Fact]
    public async Task Showing_the_state_writes_nothing()
    {
        await using var hub = Hub("eins");

        await CliRunner.RunAsync(CliRunner.HostFor(hub), "skills");

        Directory.Exists(hub.Options.SkillTarget).ShouldBeFalse();
    }

    [Fact]
    public async Task Without_the_source_folder_the_command_says_so()
    {
        await using var hub = new HubFixture();

        var (code, output, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "skills");

        code.ShouldBe(ExitCode.Ok);
        output.ShouldContain("Achtung: Die Quelle");
        output.ShouldNotContain("skills sync");
    }

    [Fact]
    public async Task With_json_the_command_prints_the_report_of_the_service()
    {
        await using var hub = Hub("eins");

        var (code, output, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "skills", "--json");

        code.ShouldBe(ExitCode.Ok);
        var report = JsonSerializer.Deserialize(output, ProtocolJson.Default.SkillReport)!;
        report.Entries.ShouldHaveSingleItem().State.ShouldBe(SkillState.Missing);
        output.ShouldContain("\"state\":\"missing\"");
        output.ShouldContain("\"action\":\"copy\"");
        output.ShouldContain("\"reads\":\"source\"");
    }

    // ---- Schreiben --------------------------------------------------------------------------------

    [Fact]
    public async Task Sync_shows_the_plan_asks_and_writes_on_yes()
    {
        await using var hub = Hub("eins", "zwei");

        var (code, output, error) = await CliRunner.RunAsync(Keyboard(hub, "j"), "skills", "sync");

        code.ShouldBe(ExitCode.Ok);
        error.ShouldBeEmpty();
        var lines = Lines(output);
        Cells(lines[1]).Take(3).ShouldBe(["eins", "fehlt im Ziel", "kopieren"]);
        lines.ShouldContain($"Ziel: {hub.Options.SkillTarget}");
        lines.ShouldContain("Plan: 2 kopieren, 0 erneuern, 0 entfernen.");
        lines[^1].ShouldBe("Schreiben? [j/N] Geschrieben.");
        File.ReadAllText(Laid(hub, "eins")).ShouldBe(Head("eins"));
        File.Exists(Laid(hub, "zwei")).ShouldBeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("n")]
    [InlineData("vielleicht")]
    public async Task Sync_writes_nothing_on_anything_but_yes(string typed)
    {
        await using var hub = Hub("eins");

        var (code, output, _) = await CliRunner.RunAsync(Keyboard(hub, typed), "skills", "sync");

        code.ShouldBe(ExitCode.Ok);
        output.ShouldEndWith("Nichts geschrieben." + Environment.NewLine);
        Directory.Exists(hub.Options.SkillTarget).ShouldBeFalse();
    }

    [Fact]
    public async Task Without_a_terminal_and_without_yes_sync_writes_nothing_and_fails()
    {
        await using var hub = Hub("eins");

        var (code, output, error) = await CliRunner.RunAsync(Piped(hub), "skills", "sync");

        code.ShouldBe(ExitCode.Failed);
        output.ShouldNotContain("Schreiben?");
        error.ShouldContain("--yes");
        Directory.Exists(hub.Options.SkillTarget).ShouldBeFalse();
    }

    [Fact]
    public async Task With_yes_sync_writes_without_asking()
    {
        await using var hub = Hub("eins");

        var (code, output, _) = await CliRunner.RunAsync(Piped(hub), "skills", "sync", "--yes");

        code.ShouldBe(ExitCode.Ok);
        output.ShouldNotContain("Schreiben?");
        Lines(output)[^1].ShouldBe("Geschrieben.");
        File.Exists(Laid(hub, "eins")).ShouldBeTrue();
    }

    [Fact]
    public async Task With_json_and_yes_sync_prints_only_the_report_after_writing()
    {
        await using var hub = Hub("eins");

        var (code, output, _) = await CliRunner.RunAsync(Piped(hub), "skills", "sync", "--yes", "--json");

        code.ShouldBe(ExitCode.Ok);
        JsonSerializer.Deserialize(output, ProtocolJson.Default.SkillReport)!
            .Entries.ShouldHaveSingleItem().State.ShouldBe(SkillState.Same);
    }

    [Fact]
    public async Task Sync_with_nothing_to_do_says_so_and_does_not_ask()
    {
        await using var hub = Hub("eins");
        await CliRunner.RunAsync(Piped(hub), "skills", "sync", "--yes");

        var (code, output, _) = await CliRunner.RunAsync(Piped(hub), "skills", "sync");

        code.ShouldBe(ExitCode.Ok);
        output.Trim().ShouldBe("Nichts zu tun.");
    }

    [Fact]
    public async Task Only_limits_the_plan_and_may_be_given_several_times()
    {
        await using var hub = Hub("eins", "zwei", "drei");

        var (code, output, _) = await CliRunner.RunAsync(
            Piped(hub), "skills", "sync", "--only", "eins", "--only", "drei", "--yes");

        code.ShouldBe(ExitCode.Ok);
        Lines(output).ShouldContain("Plan: 2 kopieren, 0 erneuern, 0 entfernen.");
        File.Exists(Laid(hub, "eins")).ShouldBeTrue();
        File.Exists(Laid(hub, "drei")).ShouldBeTrue();
        File.Exists(Laid(hub, "zwei")).ShouldBeFalse();
    }

    [Fact]
    public async Task A_skill_changed_by_hand_stays_and_is_counted_until_force_names_it()
    {
        await using var hub = Hub("eins");
        await CliRunner.RunAsync(Piped(hub), "skills", "sync", "--yes");
        File.AppendAllText(Laid(hub, "eins"), "Von Hand.\n");

        var left = await CliRunner.RunAsync(Piped(hub), "skills", "sync", "--yes");
        var forced = await CliRunner.RunAsync(Piped(hub), "skills", "sync", "--force", "eins", "--yes");

        left.Out.Trim().ShouldBe("Nichts zu tun. 1 Konflikt bleibt liegen.");
        forced.Code.ShouldBe(ExitCode.Ok);
        Cells(Lines(forced.Out)[1]).Take(3).ShouldBe(["eins", "im Ziel geändert", "überschreiben"]);
        Lines(forced.Out).ShouldContain("Plan: 0 kopieren, 0 erneuern, 0 entfernen, 1 von Hand geänderte überschreiben.");
        File.ReadAllText(Laid(hub, "eins")).ShouldBe(Head("eins"));
    }

    [Theory]
    [InlineData("--only", "gibtsnicht", "nennt der Bericht nicht")]
    [InlineData("--force", "eins", "nicht im Ziel von Hand geändert")]
    public async Task A_name_that_does_not_fit_fails_before_anything_is_asked_or_written(string option, string name, string reason)
    {
        await using var hub = Hub("eins");

        var (code, output, error) = await CliRunner.RunAsync(Keyboard(hub, "j"), "skills", "sync", option, name);

        code.ShouldBe(ExitCode.Failed);
        output.ShouldBeEmpty();
        error.ShouldContain(reason);
        Directory.Exists(hub.Options.SkillTarget).ShouldBeFalse();
    }

    [Fact]
    public async Task Sync_refuses_while_the_manifest_is_unreadable()
    {
        await using var hub = Hub("eins");
        Directory.CreateDirectory(hub.Options.SkillTarget!);
        File.WriteAllText(Path.Combine(hub.Options.SkillTarget!, SkillRules.ManifestName), "kaputt");

        var (code, _, error) = await CliRunner.RunAsync(Piped(hub), "skills", "sync", "--yes");

        code.ShouldBe(ExitCode.Failed);
        error.ShouldContain("nicht lesbar");
        File.Exists(Laid(hub, "eins")).ShouldBeFalse();
    }

    // ---- Ausnehmen --------------------------------------------------------------------------------

    [Fact]
    public async Task Exclude_and_include_say_what_becomes_of_the_skill()
    {
        await using var hub = Hub("eins");

        var excluded = await CliRunner.RunAsync(CliRunner.HostFor(hub), "skills", "exclude", "eins");
        var included = await CliRunner.RunAsync(CliRunner.HostFor(hub), "skills", "include", "eins");

        excluded.Code.ShouldBe(ExitCode.Ok);
        excluded.Out.Trim().ShouldBe("eins  ausgenommen (ausgenommen, Aktion: -)");
        included.Out.Trim().ShouldBe("eins  wieder dabei (fehlt im Ziel, Aktion: kopieren)");
    }

    [Fact]
    public async Task Excluding_a_name_that_is_no_skill_name_fails_with_the_reason()
    {
        await using var hub = Hub();

        var (code, _, error) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "skills", "exclude", "Mein Skill");

        code.ShouldBe(ExitCode.Failed);
        error.ShouldStartWith("skills exclude: ");
    }
}
