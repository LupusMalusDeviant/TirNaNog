using System.Text;
using System.Text.RegularExpressions;
using TirNaNog.Adapters;
using TirNaNog.Dienst;
using TirNaNog.Protocol;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Der ganze Weg ohne Attrappen: Dienst, echtes Pseudo-Terminal, echte Shell. Das ist der Beweis für das
/// Prinzip aus ADR 0001: der Hub tippt in ein Terminal und liest, was dort erscheint.
/// Echt heißt nicht: auf dem Rechner des Nutzers zu Hause. Der Dienst bekommt einen eigenen Benutzerordner
/// und einen eigenen Katalog, sieht von den Programmen des Rechners nur die Shell und keine Variable, und die
/// Shell lädt weder ein Profil noch den Verlauf des Nutzers (Plan 0006, Schritt 6).
/// </summary>
public sealed partial class EndToEndTests
{
    /// <summary>
    /// Ohne Profilskript und ohne PSReadLine: beides gehört dem Nutzer, und PSReadLine schriebe jede Zeile,
    /// die der Test tippt, in dessen Verlauf.
    /// </summary>
    private static readonly string[] OwnShell = ["-NoProfile", "-NonInteractive"];

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_real_shell_runs_in_a_session_and_answers_what_is_typed()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "ConPTY gibt es nur unter Windows.");
        var dataDir = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        try
        {
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
            var options = HubFixture.Relocated(dataDir, HubFixture.NewPipeName());
            await using (var hub = Hub.OpenDefault(options, "0.1.0-test", new FencedHost("powershell")))
            {
                var running = hub.RunAsync(stop.Token);
                await using (var client = await HubClient.ConnectAsync(options.PipeName, "test", HubFixture.Limit, null, Cancel))
                {
                    var shell = await client.CreateProfileAsync(
                        new ProfileCreateParams("Shell des Tests", AdapterCatalog.GenericId, Arguments: OwnShell), Cancel);
                    var session = await client.CreateSessionAsync(
                        new SessionCreateParams(shell.Id, dataDir, 120, 30), Cancel);
                    var attached = await client.AttachAsync(session.Id, 120, 30, Cancel);
                    await using var data = await HubClient.OpenDataPipeAsync(attached.DataPipe, HubFixture.Limit, Cancel);

                    // Zusammengesetzt, damit das Echo der getippten Zeile nicht schon als Antwort zählt.
                    await client.SendTextAsync(session.Id, "echo ('tirnanog' + '=lebt')", submit: true, Cancel);
                    var seen = await ReadUntilAsync(data, Alive());
                    await client.SendTextAsync(
                        session.Id, "echo ('verlauf' + '=' + [bool](Get-Module PSReadLine))", submit: true, Cancel);
                    var history = await ReadUntilAsync(data, History());
                    var installed = (await client.ListHarnessesAsync(Cancel)).Where(h => h.Installed).Select(h => h.Id);
                    var stopped = await client.StopAsync(session.Id, StopMode.Kill, Cancel);

                    seen.ShouldContain("tirnanog=lebt");
                    history.ShouldContain("verlauf=False");
                    installed.ShouldBe([AdapterCatalog.GenericId]);
                    stopped.EndedAt.ShouldNotBeNull();
                    stopped.Pid.ShouldBeNull();
                }

                await stop.CancelAsync();
                await running.WaitAsync(HubFixture.Limit, Cancel);
            }
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(dataDir, recursive: true);
        }
    }

    [GeneratedRegex("tirnanog=lebt")]
    private static partial Regex Alive();

    [GeneratedRegex("verlauf=(True|False)")]
    private static partial Regex History();

    private static async Task<string> ReadUntilAsync(Stream stream, Regex marker)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(Limits.Answer);
        var text = new StringBuilder();
        var buffer = new byte[4096];
        while (!marker.IsMatch(text.ToString()))
        {
            int read;
            try
            {
                read = await stream.ReadAsync(buffer, timeout.Token);
            }
            catch (OperationCanceledException) when (!Cancel.IsCancellationRequested)
            {
                // Was bis dahin kam, sagt, ob die Shell nur langsam war oder die Eingabe nie ankam (Plan 0006, Punkt 73).
                throw new TimeoutException(
                    $"Nach {Limits.Answer.TotalSeconds:0} s stand „{marker}“ nicht in der Ausgabe der Shell. Gelesen: „{text}“");
            }

            if (read == 0)
            {
                break;
            }

            text.Append(Encoding.UTF8.GetString(buffer, 0, read));
        }

        return text.ToString();
    }
}
