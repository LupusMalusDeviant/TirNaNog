using System.Diagnostics;
using System.IO.Pipes;
using TirNaNog.Commands;
using TirNaNog.Protocol;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests dazu, dass eine Pipe, die es gibt, an der aber keine Instanz frei ist, nicht als fehlender Dienst
/// gilt (Plan 0006, Schritt 25; Vertrag 0002, Nachtrag vom 2026-12-14). So steht es um einen Dienst, der
/// nichts mehr annimmt, und um ein fremdes Programm unter demselben Namen: der erste Client kommt noch
/// hinein, jeder weitere nicht. Hier ist es eine Pipe mit einer einzigen Instanz, die schon einen Client hat.
/// Jeder Test hat eine eigene Grenze: wartet der Client doch ohne Ende, wird der Test rot statt zu hängen.
/// <para>
/// Den Fall gibt es nur unter Windows. Anderswo kommt die Verbindung zustande, und es bleibt die Antwort
/// aus: dort zeigen die Tests, dass dasselbe herauskommt, auf dem Weg, den es schon gab.
/// </para>
/// </summary>
public sealed class PipeTakenTests
{
    private const string Silent = "antwortet kein Dienst";

    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(300);

    /// <summary>So lange wartet der Client, wenn bis zum Ende seiner Frist etwas geschehen sein muss.</summary>
    private static readonly TimeSpan Patient = TimeSpan.FromSeconds(5);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_pipe_without_a_free_instance_counts_as_taken_and_not_as_missing()
    {
        using var guard = Guard();
        var name = HubFixture.NewPipeName();
        await using var pipe = TestPipes.OwnedByUser(name);
        await using var first = await TakeAsync(pipe, name, guard.Token);
        var watch = Stopwatch.StartNew();

        await Should.ThrowAsync<HubNotAnsweringException>(
            () => HubClient.ConnectAsync(name, "test", Short, onNotification: null, guard.Token));

        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(5));
    }

    /// <summary>Wer da ist, hat so lange Zeit wie ein Dienst, der gerade startet – auch um eine Instanz frei zu machen.</summary>
    [Fact]
    public async Task A_taken_pipe_that_becomes_free_within_the_time_for_the_answer_is_connected()
    {
        using var guard = Guard();
        var name = HubFixture.NewPipeName();
        await using var pipe = TestPipes.OwnedByUser(name);
        var first = await TakeAsync(pipe, name, guard.Token);
        var answering = FreeAndAnswerAsync(pipe, first, after: Short * 2, guard.Token);

        // Zum Öffnen der Pipe weniger Zeit, als sie belegt ist.
        var client = await HubClient.ConnectAsync(
            name, "test", Short, HubFixture.Limit, onNotification: null, guard.Token);
        await using (client)
        {
            client.Hub.Version.ShouldBe("frei");
        }

        await answering.WaitAsync(HubFixture.Limit, Cancel);
    }

    /// <summary>
    /// Dann ist niemand mehr da, und wer verbinden wollte, darf einen Dienst starten.
    /// <para>
    /// Der Client fragt am Ende seiner Frist, ob es die Pipe noch gibt. Bis dahin muss sie verschwunden sein,
    /// und auf einem ausgelasteten Rechner kommt das Aufräumen spät: mit einer Frist von 1,2 Sekunden blieben
    /// dafür 750 ms, und das reichte nicht immer (Plan 0006, Punkt 53). Deshalb die lange Frist.
    /// </para>
    /// </summary>
    [Fact]
    public async Task A_taken_pipe_that_disappears_while_the_client_waits_counts_as_missing()
    {
        Assert.SkipUnless(
            OperatingSystem.IsWindows(),
            "Außerhalb von Windows kommt die Verbindung zu einer besetzten Pipe zustande; verschwindet die Pipe, bricht sie ab.");
        using var guard = Guard(20);
        var name = HubFixture.NewPipeName();
        var pipe = TestPipes.OwnedByUser(name);
        var first = await TakeAsync(pipe, name, guard.Token);
        var leaving = Task.Run(
            async () =>
            {
                await Task.Delay(Short * 1.5, guard.Token);
                await first.DisposeAsync();
                await pipe.DisposeAsync();
            },
            guard.Token);

        var error = await Should.ThrowAsync<TimeoutException>(
            () => HubClient.ConnectAsync(name, "test", Short, Patient, onNotification: null, guard.Token));

        error.ShouldNotBeOfType<HubNotAnsweringException>();
        await leaving.WaitAsync(HubFixture.Limit, Cancel);
    }

    [Fact]
    public async Task A_command_says_that_the_pipe_is_taken_and_starts_no_second_service()
    {
        using var guard = Guard(40);
        var started = false;
        var host = CliRunner.HostWithoutService() with { StartService = () => started = true, Stop = guard.Token };
        await using var pipe = TestPipes.OwnedByUser(host.PipeName);
        await using var first = await TakeAsync(pipe, host.PipeName, guard.Token);

        var (code, output, error) = await CliRunner.RunAsync(host, "ls");

        code.ShouldBe(ExitCode.Failed);
        output.ShouldBeEmpty();
        error.ShouldContain(Silent);
        error.ShouldContain(host.PipeName);
        started.ShouldBeFalse();
    }

    [Fact]
    public async Task Serve_stop_does_not_call_a_taken_pipe_no_service()
    {
        using var guard = Guard();
        var host = CliRunner.HostWithoutService() with { Stop = guard.Token };
        await using var pipe = TestPipes.OwnedByUser(host.PipeName);
        await using var first = await TakeAsync(pipe, host.PipeName, guard.Token);

        var (code, output, error) = await CliRunner.RunAsync(host, "serve", Serve.StopSwitch);

        code.ShouldBe(ExitCode.Failed);
        output.ShouldBeEmpty();
        error.ShouldContain(Silent);
        error.ShouldContain(host.PipeName);
    }

    /// <summary>Bricht ab, was länger dauert, als es mit einer Frist dauern darf.</summary>
    /// <summary>
    /// Läuft die Frist für das Öffnen ab, fragt der Client, ob es die Pipe gibt. Wird in genau dem Augenblick
    /// eine Instanz frei, gibt es sie auch – sie darf dann nicht als fehlend gelten, sonst meldete
    /// <c>serve --stop</c> „kein Dienst", und ein Befehl startete einen zweiten.
    /// </summary>
    [Fact]
    public async Task A_pipe_is_there_whether_an_instance_is_free_or_not_and_a_missing_one_is_not()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Die Nachfrage, ob es die Pipe gibt, stellt der Client nur unter Windows.");
        using var guard = Guard();
        var name = HubFixture.NewPipeName();

        LocalPipeClient.IsThere(name).ShouldBeFalse();

        await using var pipe = TestPipes.OwnedByUser(name);
        var waiting = pipe.WaitForConnectionAsync(guard.Token);
        LocalPipeClient.IsThere(name).ShouldBeTrue();

        await using var first = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await first.ConnectAsync(HubFixture.Limit, guard.Token);
        await waiting;
        LocalPipeClient.IsThere(name).ShouldBeTrue();
    }

    /// <summary>
    /// „Kein Dienst da" heißt nur eines: Windows nennt die Pipe als nicht gefunden. Jeder andere Fehler der
    /// Nachfrage – zu wenig Speicher, kein Zugriff, ein Name, den es nicht geben kann – sagt nicht, dass
    /// niemand da ist; wer daraufhin einen Dienst startete oder „es läuft keiner" meldete, riete.
    /// </summary>
    [Theory]
    [InlineData(true, 0, true)]
    [InlineData(true, 2, true)]
    [InlineData(false, 2, false)]
    [InlineData(false, 121, true)]
    [InlineData(false, 8, true)]
    [InlineData(false, 5, true)]
    [InlineData(false, 87, true)]
    [InlineData(false, 0, true)]
    public void Only_a_pipe_windows_does_not_find_is_missing(bool free, int error, bool there) =>
        LocalPipeClient.IsThere(free, error).ShouldBe(there);

    private static CancellationTokenSource Guard(int seconds = 8)
    {
        var guard = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        guard.CancelAfter(TimeSpan.FromSeconds(seconds));
        return guard;
    }

    /// <summary>Der erste Client: er hält die einzige Instanz, und niemand antwortet ihm.</summary>
    private static async Task<NamedPipeClientStream> TakeAsync(NamedPipeServerStream pipe, string name, CancellationToken stop)
    {
        var first = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await first.ConnectAsync(HubFixture.Limit, stop);
        await pipe.WaitForConnectionAsync(stop);
        return first;
    }

    /// <summary>Der erste Client geht, die Instanz wird wieder frei, und dem nächsten antwortet ein Dienst.</summary>
    private static async Task FreeAndAnswerAsync(
        NamedPipeServerStream pipe, NamedPipeClientStream first, TimeSpan after, CancellationToken stop)
    {
        await Task.Delay(after, stop);
        await first.DisposeAsync();
        pipe.Disconnect();
        await pipe.WaitForConnectionAsync(stop);
        await using var connection = new RpcConnection(pipe, (_, _, _) => Task.FromResult(RpcConnection.ToElement(
            new HelloResult("frei", ProtocolVersion.Current, Environment.ProcessId, DateTimeOffset.UnixEpoch),
            ProtocolJson.Default.HelloResult)));
        await connection.RunAsync(stop);
    }
}
