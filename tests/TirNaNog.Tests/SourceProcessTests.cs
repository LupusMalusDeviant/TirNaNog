using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using TirNaNog.Core;
using TirNaNog.Dienst;
using TirNaNog.Pty;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für den wirklichen Start einer Quelle (Vertrag 0004, Regeln 14 und 15): ein Prozess ohne Terminal,
/// dessen Ausgabe in eine Datei geht. Gestartet werden nur Programme von Windows selbst; unter anderen
/// Systemen übersprungen.
/// </summary>
public sealed class SourceProcessTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);

    private static readonly string Cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static void RequireWindows() =>
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Quellen startet der Hub nur unter Windows.");

    private static string TempFolder() => Directory.CreateTempSubdirectory("tirnanog-quelle-").FullName;

    private static async Task<string> ReadUntilAsync(string file, Func<string, bool> done)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(Limit);
        while (true)
        {
            if (File.Exists(file))
            {
                await using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream);
                var text = await reader.ReadToEndAsync(timeout.Token);
                if (done(text))
                {
                    return text;
                }
            }

            await Task.Delay(50, timeout.Token);
        }
    }

    [Fact]
    public void A_source_never_sees_the_key_variables_of_the_service()
    {
        // Regel 14 und Abo-Schutz.
        var changes = SourceProcesses.EnvironmentChanges();

        changes.Keys.ShouldBe(SubscriptionGuard.KeyVariables, ignoreOrder: true);
        changes.Values.ShouldAllBe(value => value == null);
    }

    [Fact]
    public async Task What_the_program_writes_goes_into_the_log_and_is_appended()
    {
        RequireWindows();
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var folder = TempFolder();
        var log = Path.Combine(folder, "quelle-test.log");
        await File.WriteAllTextAsync(log, "vorher\r\n", Cancel);

        var pid = DetachedProcess.Start(
            Cmd, ["/d", "/c", "echo ausgabe-der-quelle& echo fehler-der-quelle 1>&2"], new Dictionary<string, string?>(), folder, log);

        pid.ShouldBeGreaterThan(0);
        var text = await ReadUntilAsync(log, t => t.Contains("fehler-der-quelle", StringComparison.Ordinal));
        text.ShouldStartWith("vorher");
        text.ShouldContain("ausgabe-der-quelle");
    }

    [Fact]
    public async Task The_program_gets_the_changed_environment_and_an_input_that_has_ended()
    {
        RequireWindows();
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var folder = TempFolder();
        var log = Path.Combine(folder, "quelle-test.log");
        var changes = new Dictionary<string, string?> { ["TIRNANOG_PROBE"] = "gesetzt", ["TEMP"] = null };

        // "set /p" läse eine Zeile von der Eingabe; mit einer Eingabe ohne Inhalt geht es sofort weiter.
        DetachedProcess.Start(Cmd, ["/d", "/c", "set /p ZEILE= & set T & echo ende"], changes, folder, log);

        var text = await ReadUntilAsync(log, t => t.Contains("ende", StringComparison.Ordinal));
        text.ShouldContain("TIRNANOG_PROBE=gesetzt");
        text.ShouldNotContain("TEMP=");
        text.ShouldContain("TMP=");
    }

    [Fact]
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public void A_program_that_does_not_exist_is_a_start_failure_with_the_reason()
    {
        RequireWindows();
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var folder = TempFolder();

        var missing = Should.Throw<PtyStartException>(() => DetachedProcess.Start(
            Path.Combine(folder, "gibt-es-nicht.exe"), [], new Dictionary<string, string?>(), folder, Path.Combine(folder, "x.log")));
        var noFolder = Should.Throw<PtyStartException>(() => DetachedProcess.Start(
            Cmd, [], new Dictionary<string, string?>(), Path.Combine(folder, "fehlt"), Path.Combine(folder, "x.log")));

        missing.Message.ShouldContain("Programm nicht gefunden");
        noFolder.Message.ShouldContain("Ordner fehlt");
    }

    [Fact]
    public async Task A_started_source_is_alive_until_the_hub_ends_it()
    {
        RequireWindows();
        var folder = TempFolder();
        var log = Path.Combine(folder, "quelle-test.log");
        var processes = new SourceProcesses();

        var started = processes.Start(Cmd, ["/d", "/c", "echo laeuft& ping -n 60 127.0.0.1"], log);

        try
        {
            processes.IsAlive(started).ShouldBeTrue();
            (await ReadUntilAsync(log, t => t.Contains("laeuft", StringComparison.Ordinal))).ShouldContain("laeuft");

            // Dieselbe Kennung mit einer anderen Startzeit ist ein anderer Prozess (E3 a).
            processes.IsAlive(started with { StartedAt = started.StartedAt.AddMinutes(-10) }).ShouldBeFalse();
        }
        finally
        {
            processes.Terminate(started);
        }

        processes.IsAlive(started).ShouldBeFalse();
        Should.Throw<ArgumentException>(() => Process.GetProcessById(started.Pid));

        // Ein zweites Beenden ist kein Fehler.
        processes.Terminate(started);
    }

    [Fact]
    public void A_start_the_system_refuses_is_an_io_error_with_the_reason()
    {
        RequireWindows();
        var folder = TempFolder();

        var error = Should.Throw<IOException>(() => new SourceProcesses().Start(
            Path.Combine(folder, "gibt-es-nicht.exe"), [], Path.Combine(folder, "logs", "x.log")));

        error.Message.ShouldContain("Programm nicht gefunden");
    }

    [Fact]
    public void The_owner_of_a_port_is_the_process_that_listens_on_it()
    {
        RequireWindows();
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port;
        try
        {
            port = ((IPEndPoint)listener.LocalEndpoint).Port;

            LocalPorts.Listener(port).ShouldBe(Environment.ProcessId);
            new SourceProcesses().PortOwner(port).ShouldBe(Process.GetCurrentProcess().ProcessName);
        }
        finally
        {
            listener.Stop();
        }

        LocalPorts.Listener(port).ShouldBeNull();
        new SourceProcesses().PortOwner(port).ShouldBeNull();
    }

    [Fact]
    public void A_listener_on_ipv6_is_found_too()
    {
        RequireWindows();
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        Assert.SkipUnless(Socket.OSSupportsIPv6, "Dieser Rechner hat kein IPv6.");
        var listener = new TcpListener(IPAddress.IPv6Loopback, 0);
        listener.Start();
        try
        {
            LocalPorts.Listener(((IPEndPoint)listener.LocalEndpoint).Port).ShouldBe(Environment.ProcessId);
        }
        finally
        {
            listener.Stop();
        }
    }

    [Fact]
    public void Without_processes_nothing_starts_and_nothing_runs()
    {
        var none = new NoSourceProcesses();

        Should.Throw<IOException>(() => none.Start("x", [], "y"));
        none.IsAlive(new SourceProcess(1, DateTimeOffset.UtcNow)).ShouldBeFalse();
        none.PortOwner(11434).ShouldBeNull();
        none.Terminate(new SourceProcess(1, DateTimeOffset.UtcNow));
    }
}
