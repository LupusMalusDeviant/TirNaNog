using TirNaNog.Dienst;
using TirNaNog.Protocol;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>Tests für tirnanog serve (Vertrag 0002): der Dienst läuft, bis er beendet wird, und nur einmal.</summary>
public sealed class ServeCommandTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Der Dienst mit Attrappen statt ConPTY, damit der Test auf jedem System läuft.</summary>
    private static Hub OpenWithFakes(HubOptions options, string version) =>
        Hub.Open(options, new FakePtyFactory(), [], TimeProvider.System, version);

    [Fact]
    public async Task Serve_runs_until_it_is_stopped_and_answers_with_its_version()
    {
        var dataDir = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        var host = CliRunner.HostWithoutService() with { DataDir = dataDir, OpenHub = OpenWithFakes, Stop = stop.Token };
        try
        {
            var serving = CliRunner.RunAsync(host, "serve");
            string version;
            await using (var client = await HubClient.ConnectAsync(host.PipeName, "test", HubFixture.Limit, null, Cancel))
            {
                version = client.Hub.Version;
            }

            serving.IsCompleted.ShouldBeFalse();
            await stop.CancelAsync();
            var (code, output, error) = await serving.WaitAsync(HubFixture.Limit, Cancel);

            error.ShouldBeEmpty();
            code.ShouldBe(ExitCode.Ok);
            version.ShouldBe(Cli.Version);
            output.ShouldContain("Dienst läuft");
            output.ShouldContain(host.PipeName);
            output.ShouldContain("Dienst beendet");
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(dataDir, recursive: true);
        }
    }

    [Fact]
    public async Task Serve_ends_with_a_message_and_fails_when_the_service_stops_accepting()
    {
        var dataDir = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        var host = CliRunner.HostWithoutService() with
        {
            DataDir = dataDir,
            OpenHub = (options, version) =>
            {
                // Nach der ersten Verbindung lässt sich kein Zuhörer mehr anlegen.
                var hub = OpenWithFakes(options, version);
                hub.Server.NextListener = () => throw new IOException("nachgestellt: kein Zuhörer");
                return hub;
            },
        };
        try
        {
            var serving = CliRunner.RunAsync(host, "serve");
            await using (await HubClient.ConnectAsync(host.PipeName, "test", HubFixture.Limit, null, Cancel))
            {
            }

            var (code, output, error) = await serving.WaitAsync(HubFixture.Limit, Cancel);

            code.ShouldBe(ExitCode.Failed);
            error.ShouldStartWith($"serve: Das Annehmen von Verbindungen ist {HubServer.AcceptAttempts}-mal in Folge gescheitert");
            error.ShouldContain("IOException");
            error.ShouldContain(Path.Combine(dataDir, "logs", "dienst.log"));
            error.ShouldNotContain("nachgestellt");
            output.ShouldContain("Dienst beendet");
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(dataDir, recursive: true);
        }
    }

    [Fact]
    public async Task A_second_serve_reports_the_running_service_and_exits_with_zero()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Die Pipe als Einzelinstanz-Sperre gibt es so nur unter Windows.");
        await using var hub = new HubFixture();
        var host = CliRunner.HostFor(hub) with { OpenHub = OpenWithFakes };

        var (code, output, error) = await CliRunner.RunAsync(host, "serve");

        error.ShouldBeEmpty();
        code.ShouldBe(ExitCode.Ok);
        output.ShouldContain("läuft bereits");
        output.ShouldContain("0.1.0-test");
        output.ShouldContain(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task Stop_ends_the_running_service_and_says_how_many_sessions_went_with_it()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        await hub.CreateAsync(client);

        var (code, output, error) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "serve", "--stop");
        await hub.Stopped.WaitAsync(HubFixture.Limit, Cancel);

        error.ShouldBeEmpty();
        code.ShouldBe(ExitCode.Ok);
        output.ShouldContain("1 laufende Sitzung");
        output.ShouldContain("Dienst beendet");
    }

    [Fact]
    public async Task Stop_without_sessions_says_that_none_was_running()
    {
        await using var hub = new HubFixture();

        var (code, output, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "serve", "--stop");
        await hub.Stopped.WaitAsync(HubFixture.Limit, Cancel);

        code.ShouldBe(ExitCode.Ok);
        output.ShouldContain("es lief keine Sitzung");
    }

    [Fact]
    public async Task Stop_without_a_service_starts_none_and_exits_with_zero()
    {
        var opened = false;
        var host = CliRunner.HostWithoutService() with
        {
            OpenHub = (_, _) =>
            {
                opened = true;
                throw new InvalidOperationException("serve --stop darf keinen Dienst starten.");
            },
        };

        var (code, output, error) = await CliRunner.RunAsync(host, "serve", "--stop");

        error.ShouldBeEmpty();
        code.ShouldBe(ExitCode.Ok);
        output.ShouldContain("Es läuft kein Dienst");
        output.ShouldContain(host.PipeName);
        opened.ShouldBeFalse();
    }

    [Theory]
    [InlineData("--stop", "jetzt")]
    [InlineData("--halt")]
    public async Task Serve_refuses_arguments_it_does_not_know(params string[] arguments)
    {
        var (code, _, error) = await CliRunner.RunAsync(CliRunner.HostWithoutService(), ["serve", .. arguments]);

        code.ShouldBe(ExitCode.Usage);
        error.ShouldContain("unerwartete Argumente");
    }

    [Fact]
    public async Task Where_the_service_cannot_run_serve_says_why()
    {
        var host = CliRunner.HostWithoutService() with
        {
            OpenHub = (_, _) => throw new PlatformNotSupportedException("Der Dienst braucht ConPTY und läuft nur unter Windows."),
        };

        var (code, _, error) = await CliRunner.RunAsync(host, "serve");

        code.ShouldBe(ExitCode.Failed);
        error.ShouldContain("nur unter Windows");
    }
}
