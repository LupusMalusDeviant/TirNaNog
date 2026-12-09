using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using TirNaNog.Core;
using TirNaNog.Dienst;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für die eine Klasse, die Quellen über HTTP fragt (Vertrag 0004, Regeln 12 und 13), gegen einen
/// Server auf diesem Rechner, den es nur im Test gibt: nur GET, nur die Pfade der Regel, nur dieser Rechner.
/// </summary>
public sealed class SourceProbeTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Ein Port, auf dem gerade niemand lauscht.</summary>
    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    [Fact]
    public async Task It_reads_a_path_with_get_and_gives_status_and_text()
    {
        await using var server = new LoopbackServer().Answer("/api/version", 200, """{"version":"0.40.13"}""");
        using var probe = new HttpSourceProbe();

        var answer = await probe.GetAsync(server.Endpoint, "/api/version", Cancel);

        answer.ShouldNotBeNull();
        answer.Status.ShouldBe(200);
        answer.Body.ShouldBe("""{"version":"0.40.13"}""");
        server.Requests.ShouldBe(["GET /api/version HTTP/1.1"]);
    }

    [Fact]
    public async Task Another_status_is_an_answer_too()
    {
        await using var server = new LoopbackServer().Answer("/health", 503, """{"error":{"message":"Loading model"}}""");
        using var probe = new HttpSourceProbe();

        var answer = await probe.GetAsync(server.Endpoint, "/health", Cancel);

        answer.ShouldNotBeNull();
        answer.Status.ShouldBe(503);
        answer.Body.ShouldContain("Loading model");
    }

    [Theory]
    [InlineData("/api/generate")]
    [InlineData("/api/chat")]
    [InlineData("/v1/chat/completions")]
    [InlineData("/v1/messages")]
    [InlineData("/v1/responses")]
    [InlineData("/api/version?x=1")]
    [InlineData("/")]
    public async Task A_path_outside_rule_13_is_refused_before_anything_is_sent(string path)
    {
        // Der Hub ruft kein Modell auf, auch kein lokales: an diesen Pfaden käme er nicht einmal lesend vorbei.
        await using var server = new LoopbackServer();
        using var probe = new HttpSourceProbe();

        await Should.ThrowAsync<InvalidOperationException>(() => probe.GetAsync(server.Endpoint, path, Cancel));

        server.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("http://192.168.1.20:11434")]
    [InlineData("http://ollama.com:80")]
    [InlineData("https://127.0.0.1:11434")]
    [InlineData("http://127.0.0.1:11434/v1")]
    [InlineData("http://nutzer:wort@127.0.0.1:11434")]
    public async Task An_address_outside_this_machine_is_refused(string endpoint)
    {
        using var probe = new HttpSourceProbe();

        var error = await Should.ThrowAsync<InvalidOperationException>(() => probe.GetAsync(endpoint, "/api/version", Cancel));

        error.Message.ShouldStartWith("Die Quelle wird nicht gefragt");
    }

    [Fact]
    public async Task Nobody_on_the_port_is_no_answer()
    {
        using var probe = new HttpSourceProbe();

        var answer = await probe.GetAsync($"http://127.0.0.1:{FreePort()}", "/api/version", Cancel);

        answer.ShouldBeNull();
    }

    [Fact]
    public async Task A_source_that_takes_longer_than_two_seconds_counts_as_silent()
    {
        // Regel 13.
        await using var server = new LoopbackServer().Answer("/api/version", 200, "{}", TimeSpan.FromSeconds(30));
        using var probe = new HttpSourceProbe();
        var watch = Stopwatch.StartNew();

        var answer = await probe.GetAsync(server.Endpoint, "/api/version", Cancel);

        answer.ShouldBeNull();
        watch.Elapsed.ShouldBeGreaterThan(SourceRules.AnswerLimit - TimeSpan.FromMilliseconds(300));
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task A_redirect_is_reported_and_not_followed()
    {
        // Sonst führte eine Quelle den Dienst an eine Adresse, die er nie geprüft hat.
        await using var target = new LoopbackServer().Answer("/api/version", 200, "anderswo");
        await using var server = new LoopbackServer().Answer("/api/version", 302, "weiter");
        using var probe = new HttpSourceProbe();

        var answer = await probe.GetAsync(server.Endpoint, "/api/version", Cancel);

        answer.ShouldNotBeNull();
        answer.Status.ShouldBe(302);
        target.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_silent_probe_never_answers()
    {
        (await new SilentSourceProbe().GetAsync("http://127.0.0.1:11434", "/api/version", Cancel)).ShouldBeNull();
    }
}
