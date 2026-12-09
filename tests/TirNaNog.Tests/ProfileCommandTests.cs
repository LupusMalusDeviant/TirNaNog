using System.Text.Json;
using System.Text.RegularExpressions;
using TirNaNog.Protocol;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für den Befehl <c>profile ls</c> gegen Vertrag 0004. Der Dienst läuft mit Attrappen; was die Quelle
/// antwortet, gibt der Test vor.
/// </summary>
public sealed partial class ProfileCommandTests
{
    private const string Local = "http://127.0.0.1:11434";

    /// <summary>Die Zellen einer Zeile der Tabelle: getrennt durch mindestens zwei Leerzeichen.</summary>
    private static string[] Cells(string line) => Gap().Split(line.Trim());

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex Gap();

    [Fact]
    public void The_help_names_the_profile_command()
    {
        Cli.Usage.ShouldContain("tirnanog profile ls");
        Cli.Usage.ShouldNotContain("Beschreibung folgt");
    }

    [Theory]
    [InlineData("profile")]
    [InlineData("profile", "gibts-nicht")]
    [InlineData("profile", "ls", "zu-viel")]
    [InlineData("profile", "add", "x")]
    [InlineData("profile", "ls", "--unbekannt")]
    public async Task Wrong_calls_exit_with_usage_and_reach_no_service(params string[] args)
    {
        var (code, output, error) = await CliRunner.RunAsync(CliRunner.HostWithoutService(), args);

        code.ShouldBe(ExitCode.Usage);
        output.ShouldBeEmpty();
        error.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task Ls_shows_the_built_in_profiles_with_what_they_run_on()
    {
        await using var hub = new HubFixture();

        var (code, output, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "profile", "ls");

        code.ShouldBe(ExitCode.Ok);
        var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Cells(lines[0]).ShouldBe(["PROFIL", "CLI", "LÄUFT ÜBER", "QUELLE", "MODELL", "START"]);
        Cells(lines[1]).ShouldBe(["claude-abo", "claude", "dein Abo", "-", "-", "bereit"]);
        Cells(lines.Single(l => l.StartsWith("codex-abo", StringComparison.Ordinal)))
            .ShouldBe(["codex-abo", "codex", "dein Abo", "-", "-", "nein: Codex ist auf diesem Rechner nicht installiert."]);
        Cells(lines.Single(l => l.StartsWith("generic-shell", StringComparison.Ordinal)))
            .ShouldBe(["generic-shell", "generic", "lokal", "-", "-", "bereit"]);
    }

    [Fact]
    public async Task Ls_shows_own_profiles_with_source_and_model_even_as_the_first_call()
    {
        // Die Befehlszeile ist hier der einzige Client: der Dienst fragt die Quelle für sie, bevor er sagt,
        // ob das Profil startbar ist.
        await using var hub = new HubFixture();
        hub.Hub.Sources.Add(new SourceAddParams("ollama", "Ollama", Local));
        hub.Probe.Ollama(Local);
        hub.Hub.Profiles.Create(new ProfileCreateParams("Claude lokal", "claude", "ollama", "qwen3-coder:30b"));
        hub.Hub.Profiles.Create(new ProfileCreateParams("Claude mit Kimi", "claude", "ollama", "kimi-k3:cloud"));
        hub.Hub.Profiles.Create(new ProfileCreateParams("Claude ohne Modell dort", "claude", "ollama", "fehlt:1b"));

        var (code, output, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "profile", "ls");

        code.ShouldBe(ExitCode.Ok);
        var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Cells(lines.Single(l => l.StartsWith("claude-lokal", StringComparison.Ordinal)))
            .ShouldBe(["claude-lokal", "claude", "lokal", "ollama", "qwen3-coder:30b", "bereit"]);
        Cells(lines.Single(l => l.StartsWith("claude-mit-kimi", StringComparison.Ordinal)))
            .ShouldBe(["claude-mit-kimi", "claude", "über die Quelle ins Netz", "ollama", "kimi-k3:cloud", "bereit"]);
        Cells(lines.Single(l => l.StartsWith("claude-ohne-modell-dort", StringComparison.Ordinal)))
            .ShouldBe(
            [
                "claude-ohne-modell-dort", "claude", "lokal", "ollama", "fehlt:1b",
                "nein: Die Quelle Ollama führt das Modell fehlt:1b nicht.",
            ]);
    }

    [Fact]
    public async Task Json_gives_the_raw_answer_of_the_service()
    {
        await using var hub = new HubFixture();
        hub.Hub.Profiles.Create(new ProfileCreateParams("Claude leise", "claude", Arguments: ["--verbose"]));

        var (code, output, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "profile", "ls", "--json");

        code.ShouldBe(ExitCode.Ok);
        using var document = JsonDocument.Parse(output);
        var own = document.RootElement.EnumerateArray().Single(p => p.GetProperty("id").GetString() == "claude-leise");
        own.GetProperty("builtIn").GetBoolean().ShouldBeFalse();
        own.GetProperty("billing").GetString().ShouldBe("subscription");
        own.GetProperty("arguments").EnumerateArray().Select(a => a.GetString()).ShouldBe(["--verbose"]);
        own.GetProperty("sourceId").ValueKind.ShouldBe(JsonValueKind.Null);
        document.RootElement.EnumerateArray().First().GetProperty("builtIn").GetBoolean().ShouldBeTrue();
    }
}
