using System.Text;
using TirNaNog.Dienst;
using TirNaNog.Protocol;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Der ganze Weg ohne Attrappen: Dienst, echtes Pseudo-Terminal, echte Shell. Das ist der Beweis für das
/// Prinzip aus ADR 0001: der Hub tippt in ein Terminal und liest, was dort erscheint.
/// </summary>
public sealed class EndToEndTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_real_shell_runs_in_a_session_and_answers_what_is_typed()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "ConPTY gibt es nur unter Windows.");
        var dataDir = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        try
        {
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
            var options = new HubOptions(dataDir, HubFixture.NewPipeName());
            await using (var hub = Hub.OpenDefault(options, "0.1.0-test"))
            {
                var running = hub.RunAsync(stop.Token);
                await using (var client = await HubClient.ConnectAsync(options.PipeName, "test", HubFixture.Limit, null, Cancel))
                {
                    var session = await client.CreateSessionAsync(
                        new SessionCreateParams("generic-shell", dataDir, 120, 30), Cancel);
                    var attached = await client.AttachAsync(session.Id, 120, 30, Cancel);
                    await using var data = await HubClient.OpenDataPipeAsync(attached.DataPipe, HubFixture.Limit, Cancel);

                    // Zusammengesetzt, damit das Echo der getippten Zeile nicht schon als Antwort zählt.
                    await client.SendTextAsync(session.Id, "echo ('tirnanog' + '=lebt')", submit: true, Cancel);
                    var seen = await ReadUntilAsync(data, "tirnanog=lebt");
                    var stopped = await client.StopAsync(session.Id, StopMode.Kill, Cancel);

                    seen.ShouldContain("tirnanog=lebt");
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

    private static async Task<string> ReadUntilAsync(Stream stream, string marker)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        var text = new StringBuilder();
        var buffer = new byte[4096];
        while (!text.ToString().Contains(marker, StringComparison.Ordinal))
        {
            var read = await stream.ReadAsync(buffer, timeout.Token);
            if (read == 0)
            {
                break;
            }

            text.Append(Encoding.UTF8.GetString(buffer, 0, read));
        }

        return text.ToString();
    }
}
