using TirNaNog.Core;
using TirNaNog.Dienst;
using TirNaNog.Protocol;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für die Modell-Quellen im Dienst gegen Vertrag 0004 (Regeln 11 bis 17, E2 und E3): über die echte
/// Pipe, mit dem echten Client. Was die Quellen antworten und welche Prozesse laufen, gibt der Test vor.
/// </summary>
public sealed class SourceServiceTests
{
    private const string Local = "http://127.0.0.1:11434";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static async Task<RpcException> FailsAsync(Func<Task> call) => await Should.ThrowAsync<RpcException>(call);

    /// <summary>Eine Datei, die als Programm einer Quelle taugt: es muss sie nur geben.</summary>
    private static string Program(string dataDir, string name = "quelle.exe")
    {
        var path = Path.Combine(dataDir, name);
        File.WriteAllText(path, string.Empty);
        return path;
    }

    private static Task<ModelSource> AddAsync(
        HubFixture hub, HubClient client, string name = "Ollama", string endpoint = Local, bool startable = true) =>
        client.AddSourceAsync(
            new SourceAddParams("ollama", name, endpoint, startable ? Program(hub.DataDir) : null, startable ? ["serve"] : null),
            Cancel);

    private static async Task<ModelSource> OnlyAsync(HubClient client, string sourceId) =>
        (await client.RefreshSourcesAsync(sourceId, Cancel)).ShouldHaveSingleItem();

    private static async Task EventuallyAsync(Func<bool> condition)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(HubFixture.Limit);
        while (!condition())
        {
            await Task.Delay(15, timeout.Token);
        }
    }

    private static void Discard(string dataDir)
    {
        try
        {
            Directory.Delete(dataDir, recursive: true);
        }
        catch (IOException)
        {
            // SQLite gibt die Datei unter Windows manchmal erst später frei.
        }
    }

    [Fact]
    public async Task Without_sources_the_list_is_empty()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        (await client.ListSourcesAsync(Cancel)).ShouldBeEmpty();
        hub.Probe.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_installed_ollama_becomes_a_source_once_and_stays_away_after_the_user_removed_it()
    {
        // Regel 11.
        var dataDir = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        try
        {
            var host = new FakeHost().Install("ollama", "ollama version is 0.40.13");
            await using (var first = new HubFixture(dataDir, host))
            {
                var client = await first.ConnectAsync();

                var source = (await client.ListSourcesAsync(Cancel)).ShouldHaveSingleItem();

                source.Id.ShouldBe("ollama");
                source.Kind.ShouldBe("ollama");
                source.Name.ShouldBe("Ollama");
                source.Endpoint.ShouldBe("http://127.0.0.1:11434");
                source.Program.ShouldBe(@"C:\fake\ollama.exe");
                source.Arguments.ShouldBe(["serve"]);
                source.Apis.ShouldBe([SourceApis.Anthropic, SourceApis.OpenAiChat, SourceApis.OpenAiResponses]);
                source.ToolCalls.ShouldBeTrue();
                source.Managed.ShouldBeFalse();

                await client.RemoveSourceAsync("ollama", Cancel);
            }

            await using var second = new HubFixture(dataDir, host);
            var again = await second.ConnectAsync();

            (await again.ListSourcesAsync(Cancel)).ShouldBeEmpty();
        }
        finally
        {
            Discard(dataDir);
        }
    }

    [Fact]
    public async Task Llama_server_and_strata_are_entered_by_the_user_and_get_what_their_kind_speaks()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        var llama = await client.AddSourceAsync(
            new SourceAddParams("llama-server", "Qwen lokal", "http://localhost:8080", Program(hub.DataDir), ["-m", "qwen.gguf", "--port", "8080"]),
            Cancel);
        var strata = await client.AddSourceAsync(new SourceAddParams("strata", "Strata", "http://127.0.0.1:8787"), Cancel);

        llama.Id.ShouldBe("qwen-lokal");
        llama.Endpoint.ShouldBe("http://localhost:8080");
        llama.Arguments.ShouldBe(["-m", "qwen.gguf", "--port", "8080"]);
        llama.ToolCalls.ShouldBeTrue();
        llama.State.ShouldBe(SourceState.Unknown);
        strata.Program.ShouldBeNull();
        strata.Arguments.ShouldBeEmpty();
        strata.Apis.ShouldBe([SourceApis.Anthropic, SourceApis.OpenAiChat]);
        strata.ToolCalls.ShouldBeFalse();
        (await hub.Notifications.WaitForSourceAsync(s => s.Id == "strata")).Kind.ShouldBe("strata");
    }

    [Fact]
    public async Task Add_refuses_what_does_not_fit_and_names_the_field()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var program = Program(hub.DataDir);
        await AddAsync(hub, client);

        async Task RefusedAsync(SourceAddParams parameters, string field)
        {
            var error = await FailsAsync(() => client.AddSourceAsync(parameters, Cancel));
            error.Code.ShouldBe(ErrorCodes.SourceInvalid);
            error.Data!.Value.GetProperty("field").GetString().ShouldBe(field);
        }

        await RefusedAsync(new SourceAddParams("vllm", "Neu", "http://127.0.0.1:8000"), "kind");
        await RefusedAsync(new SourceAddParams("strata", new string('x', 61), "http://127.0.0.1:8000"), "name");
        await RefusedAsync(new SourceAddParams("strata", "Neu", "http://192.168.1.20:8000"), "endpoint");
        await RefusedAsync(new SourceAddParams("strata", "Neu", "https://127.0.0.1:8000"), "endpoint");
        await RefusedAsync(new SourceAddParams("strata", "Neu", Local), "endpoint");
        await RefusedAsync(new SourceAddParams("strata", "Neu", "http://127.0.0.1:8000", "llama-server.exe"), "program");
        await RefusedAsync(new SourceAddParams("strata", "Neu", "http://127.0.0.1:8000", Path.Combine(hub.DataDir, "fehlt.exe")), "program");
        await RefusedAsync(new SourceAddParams("strata", "Neu", "http://127.0.0.1:8000", program, ["--api-key", "abc"]), "arguments");

        (await FailsAsync(() => client.AddSourceAsync(new SourceAddParams("strata", " ", "http://127.0.0.1:8000"), Cancel)))
            .Code.ShouldBe(ErrorCodes.InvalidParams);
        (await client.ListSourcesAsync(Cancel)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_second_source_with_the_same_name_gets_its_own_id()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        var first = await AddAsync(hub, client);
        var second = await AddAsync(hub, client, endpoint: "http://127.0.0.1:11435");

        first.Id.ShouldBe("ollama");
        second.Id.ShouldBe("ollama-2");
    }

    [Fact]
    public async Task A_source_that_answers_is_running_with_its_version_and_models()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        await AddAsync(hub, client);
        hub.Probe.Ollama(Local, loaded: "qwen3-coder:30b");

        var source = await OnlyAsync(client, "ollama");

        source.State.ShouldBe(SourceState.Running);
        source.StateDetail.ShouldBeNull();
        source.Version.ShouldBe("0.40.13");
        source.Managed.ShouldBeFalse();
        source.CheckedAt.ShouldBe(hub.Time.GetUtcNow());
        source.Models.ShouldBe(
        [
            new SourceModel("qwen3-coder:30b", Loaded: true, Remote: false, 18556700000),
            new SourceModel("kimi-k3:cloud", Loaded: false, Remote: true, 308),
        ]);
        (await hub.Notifications.WaitForSourceAsync(s => s.State == SourceState.Running)).Models.Count.ShouldBe(2);

        // Regel 13: gefragt wird nur an den Pfaden der Art.
        hub.Probe.Calls.Select(c => c.Path).Distinct().ShouldBe(["/api/version", "/api/tags", "/api/ps"], ignoreOrder: true);
        hub.Probe.Calls.ShouldAllBe(c => c.Endpoint == Local);
    }

    [Fact]
    public async Task A_silent_source_is_stopped_and_not_asked_any_further()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        await AddAsync(hub, client);
        hub.Probe.Ollama(Local);
        (await OnlyAsync(client, "ollama")).State.ShouldBe(SourceState.Running);
        hub.Probe.Silence(Local);
        var before = hub.Probe.Calls.Count;

        var source = await OnlyAsync(client, "ollama");

        source.State.ShouldBe(SourceState.Stopped);
        source.StateDetail.ShouldBeNull();
        source.Version.ShouldBeNull();
        source.Models.ShouldBeEmpty();
        hub.Probe.Calls.Skip(before).ShouldAllBe(c => c.Path == "/api/version");
    }

    [Fact]
    public async Task A_silent_source_whose_port_is_held_says_by_whom()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        await AddAsync(hub, client);
        hub.Processes.Ports[11434] = "com.docker.backend";

        var source = await OnlyAsync(client, "ollama");

        source.State.ShouldBe(SourceState.Stopped);
        source.StateDetail.ShouldBe("antwortet nicht; Port 11434 hält com.docker.backend");
    }

    [Fact]
    public async Task Something_else_that_answers_on_the_address_is_failed_with_the_reason()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        await AddAsync(hub, client);
        hub.Probe.Answer(Local, "/api/version", 200, "<html>Willkommen</html>");

        var source = await OnlyAsync(client, "ollama");

        source.State.ShouldBe(SourceState.Failed);
        source.StateDetail.ShouldBe("antwortet nicht wie Ollama");
    }

    [Fact]
    public async Task A_llama_server_that_reads_its_model_is_starting_without_the_hub_having_started_it()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        await client.AddSourceAsync(new SourceAddParams("llama-server", "Lokal", "http://127.0.0.1:8080"), Cancel);
        hub.Probe.Answer("http://127.0.0.1:8080", "/health", 503, """{"error":{"message":"Loading model"}}""");

        var source = await OnlyAsync(client, "lokal");

        source.State.ShouldBe(SourceState.Starting);
        source.StateDetail.ShouldBe("lädt das Modell");
        source.Managed.ShouldBeFalse();
    }

    [Fact]
    public async Task Refresh_without_an_id_asks_every_source()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        await AddAsync(hub, client);
        await client.AddSourceAsync(new SourceAddParams("strata", "Strata", "http://127.0.0.1:8787"), Cancel);
        hub.Probe.Ollama(Local).Answer("http://127.0.0.1:8787", "/v1/models", 200, """{"data":[{"id":"strata-lokal"}]}""");

        var sources = await client.RefreshSourcesAsync(null, Cancel);

        sources.Select(s => (s.Id, s.State)).ShouldBe([("ollama", SourceState.Running), ("strata", SourceState.Running)]);
        sources[1].Models.ShouldBe([new SourceModel("strata-lokal", Loaded: false, Remote: false, null)]);
    }

    [Fact]
    public async Task The_list_asks_first_when_nobody_has_asked_for_15_seconds()
    {
        // Ohne Client fragt der Dienst nicht; die Befehlszeile bekäme sonst immer "unknown".
        await using var hub = new HubFixture();
        hub.Hub.Sources.Add(new SourceAddParams("ollama", "Ollama", Local));
        hub.Probe.Ollama(Local);
        var client = await hub.ConnectAsync();

        (await client.ListSourcesAsync(Cancel)).ShouldHaveSingleItem().State.ShouldBe(SourceState.Running);

        hub.Probe.Silence(Local);
        (await client.ListSourcesAsync(Cancel)).ShouldHaveSingleItem().State.ShouldBe(SourceState.Running);

        hub.Time.Advance(SourceRules.Interval);
        (await client.ListSourcesAsync(Cancel)).ShouldHaveSingleItem().State.ShouldBe(SourceState.Stopped);
    }

    [Fact]
    public async Task The_tick_asks_every_15_seconds_and_only_while_a_client_is_connected()
    {
        // Regel 13. Ohne verbundenen Client ruft hier nur der Test den Takt mit "verbunden".
        await using var hub = new HubFixture();
        hub.Hub.Sources.Add(new SourceAddParams("ollama", "Ollama", Local));

        await hub.Hub.Sources.Tick(clientConnected: false);
        hub.Probe.Calls.ShouldBeEmpty();

        await hub.Hub.Sources.Tick(clientConnected: true);
        var first = hub.Probe.Calls.Count;
        first.ShouldBeGreaterThan(0);

        hub.Time.Advance(SourceRules.Interval - TimeSpan.FromSeconds(1));
        await hub.Hub.Sources.Tick(clientConnected: true);
        hub.Probe.Calls.Count.ShouldBe(first);

        hub.Time.Advance(TimeSpan.FromSeconds(1));
        await hub.Hub.Sources.Tick(clientConnected: true);
        hub.Probe.Calls.Count.ShouldBeGreaterThan(first);
        hub.Hub.Sources.List().ShouldHaveSingleItem().State.ShouldBe(SourceState.Stopped);
    }

    [Fact]
    public async Task The_service_never_starts_a_source_by_itself()
    {
        // Regel 17.
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        await AddAsync(hub, client);

        for (var round = 0; round < 3; round++)
        {
            hub.Time.Advance(SourceRules.Interval);
            await hub.Hub.Sources.Tick(clientConnected: true);
            await client.RefreshSourcesAsync(null, Cancel);
        }

        await hub.CreateAsync(client);
        hub.Processes.Started.ShouldBeEmpty();
    }

    [Fact]
    public async Task Start_without_a_program_is_refused()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        await AddAsync(hub, client, startable: false);

        var error = await FailsAsync(() => client.StartSourceAsync("ollama", Cancel));

        error.Code.ShouldBe(ErrorCodes.SourceControl);
        error.Data!.Value.GetProperty("reason").GetString()!.ShouldContain("kein Programm");
        hub.Processes.Started.ShouldBeEmpty();
    }

    [Fact]
    public async Task Start_is_refused_when_the_program_has_gone()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var source = await AddAsync(hub, client);
        File.Delete(source.Program!);

        var error = await FailsAsync(() => client.StartSourceAsync("ollama", Cancel));

        error.Code.ShouldBe(ErrorCodes.SourceControl);
        error.Message.ShouldBe($"Programm fehlt: {source.Program}");
        hub.Processes.Started.ShouldBeEmpty();
    }

    [Fact]
    public async Task Start_runs_the_program_and_the_source_is_starting_until_it_answers()
    {
        // Regeln 14 und 15.
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var added = await AddAsync(hub, client);

        var starting = await client.StartSourceAsync("ollama", Cancel);

        starting.State.ShouldBe(SourceState.Starting);
        starting.Managed.ShouldBeTrue();
        var started = hub.Processes.Started.ShouldHaveSingleItem();
        started.Program.ShouldBe(added.Program);
        started.Arguments.ShouldBe(["serve"]);
        started.LogFile.ShouldBe(Path.Combine(hub.DataDir, "logs", "quelle-ollama.log"));
        (await OnlyAsync(client, "ollama")).State.ShouldBe(SourceState.Starting);

        hub.Probe.Ollama(Local);
        var running = await OnlyAsync(client, "ollama");

        running.State.ShouldBe(SourceState.Running);
        running.Managed.ShouldBeTrue();
        running.Models.Count.ShouldBe(2);
    }

    [Fact]
    public async Task A_starting_source_is_asked_every_two_seconds_even_without_a_client()
    {
        // Die Frist aus Regel 14 läuft, ob jemand zusieht oder nicht.
        await using var hub = new HubFixture();
        hub.Hub.Sources.Add(new SourceAddParams("ollama", "Ollama", Local, Program(hub.DataDir), ["serve"]));
        await hub.Hub.Sources.StartAsync("ollama", Cancel);
        hub.Probe.Ollama(Local);

        hub.Time.Advance(SourceManager.StartingInterval);
        await hub.Hub.Sources.Tick(clientConnected: false);

        // Der Takt des Dienstes kann dem Test zuvorgekommen sein; gefragt wird so oder so.
        await EventuallyAsync(() => hub.Hub.Sources.List()[0].State == SourceState.Running);
        var asked = hub.Probe.Calls.Count;

        // Läuft sie, fragt ohne Client niemand mehr.
        hub.Time.Advance(SourceRules.Interval);
        await hub.Hub.Sources.Tick(clientConnected: false);
        hub.Probe.Calls.Count.ShouldBe(asked);
    }

    [Fact]
    public async Task Start_is_refused_while_the_source_already_runs_or_starts()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        await AddAsync(hub, client);
        hub.Probe.Ollama(Local);

        var running = await FailsAsync(() => client.StartSourceAsync("ollama", Cancel));

        running.Code.ShouldBe(ErrorCodes.SourceControl);
        running.Message.ShouldBe("Die Quelle läuft bereits.");
        hub.Processes.Started.ShouldBeEmpty();

        hub.Probe.Silence(Local);
        await client.StartSourceAsync("ollama", Cancel);
        var twice = await FailsAsync(() => client.StartSourceAsync("ollama", Cancel));

        twice.Message.ShouldBe("Die Quelle startet bereits.");
        hub.Processes.Started.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Start_is_refused_when_the_port_is_taken_and_says_by_whom()
    {
        // Regel 14, letzter Satz.
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        await AddAsync(hub, client);
        hub.Processes.Ports[11434] = "com.docker.backend";

        var error = await FailsAsync(() => client.StartSourceAsync("ollama", Cancel));

        error.Code.ShouldBe(ErrorCodes.SourceControl);
        error.Data!.Value.GetProperty("reason").GetString().ShouldBe("Port 11434 belegt von com.docker.backend");
        hub.Processes.Started.ShouldBeEmpty();
        (await client.ListSourcesAsync(Cancel)).ShouldHaveSingleItem().Managed.ShouldBeFalse();
    }

    [Fact]
    public async Task A_start_the_system_refuses_fails_with_its_reason()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        await AddAsync(hub, client);
        hub.Processes.FailWith = "CreateProcess: Zugriff verweigert";

        var error = await FailsAsync(() => client.StartSourceAsync("ollama", Cancel));

        error.Code.ShouldBe(ErrorCodes.SourceControl);
        error.Message.ShouldBe("CreateProcess: Zugriff verweigert");
        var source = await OnlyAsync(client, "ollama");
        source.State.ShouldBe(SourceState.Failed);
        source.StateDetail.ShouldBe("CreateProcess: Zugriff verweigert");
        source.Managed.ShouldBeFalse();

        // Ein neuer Versuch ist erlaubt.
        hub.Processes.FailWith = null;
        (await client.StartSourceAsync("ollama", Cancel)).State.ShouldBe(SourceState.Starting);
    }

    [Fact]
    public async Task A_started_source_that_stays_silent_fails_after_120_seconds_with_the_end_of_its_output()
    {
        // Regel 14.
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        await AddAsync(hub, client);
        Directory.CreateDirectory(Path.Combine(hub.DataDir, "logs"));
        await File.WriteAllTextAsync(Path.Combine(hub.DataDir, "logs", "quelle-ollama.log"), "ALTER LAUF: alles gut\n", Cancel);
        hub.Processes.Output = "lade Einstellungen\r\n\r\nsuche Modelle\r\nFehler: Port nicht gebunden\r\n";
        await client.StartSourceAsync("ollama", Cancel);

        hub.Time.Advance(SourceRules.StartLimit);
        (await OnlyAsync(client, "ollama")).State.ShouldBe(SourceState.Starting);

        hub.Time.Advance(TimeSpan.FromSeconds(1));
        var failed = await OnlyAsync(client, "ollama");

        failed.State.ShouldBe(SourceState.Failed);
        failed.StateDetail.ShouldBe(
            "antwortet nach 120 Sekunden nicht: lade Einstellungen | suche Modelle | Fehler: Port nicht gebunden");
        (await hub.Notifications.WaitForSourceAsync(s => s.State == SourceState.Failed)).Id.ShouldBe("ollama");

        // Der Grund bleibt stehen, und der Prozess gehört weiter dem Hub: der Nutzer kann ihn stoppen.
        hub.Time.Advance(SourceRules.Interval);
        var later = await OnlyAsync(client, "ollama");
        later.State.ShouldBe(SourceState.Failed);
        later.StateDetail.ShouldBe(failed.StateDetail);
        later.Managed.ShouldBeTrue();
        (await client.StopSourceAsync("ollama", Cancel)).State.ShouldBe(SourceState.Stopped);
    }

    [Fact]
    public async Task A_started_source_whose_process_ends_fails_at_once_with_the_end_of_its_output()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        await AddAsync(hub, client);
        hub.Processes.Output = "Error: listen tcp 127.0.0.1:11434: bind: address already in use\n";
        await client.StartSourceAsync("ollama", Cancel);
        hub.Processes.Exit(hub.Processes.Started[0].Pid);

        var failed = await OnlyAsync(client, "ollama");

        failed.State.ShouldBe(SourceState.Failed);
        failed.StateDetail.ShouldBe(
            "Der Prozess hat sich beendet: Error: listen tcp 127.0.0.1:11434: bind: address already in use");
        failed.Managed.ShouldBeFalse();
        (await FailsAsync(() => client.StopSourceAsync("ollama", Cancel))).Code.ShouldBe(ErrorCodes.SourceControl);
    }

    [Fact]
    public async Task A_source_that_loads_its_model_longer_than_120_seconds_keeps_starting()
    {
        // Die Frist gilt einer stummen Quelle; wer "lade noch" antwortet, ist nicht gescheitert.
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        await client.AddSourceAsync(
            new SourceAddParams("llama-server", "Lokal", "http://127.0.0.1:8080", Program(hub.DataDir), ["-m", "gross.gguf"]), Cancel);
        await client.StartSourceAsync("lokal", Cancel);
        hub.Probe.Answer("http://127.0.0.1:8080", "/health", 503, """{"error":{"message":"Loading model"}}""");

        hub.Time.Advance(SourceRules.StartLimit + TimeSpan.FromMinutes(5));
        var loading = await OnlyAsync(client, "lokal");

        loading.State.ShouldBe(SourceState.Starting);
        loading.StateDetail.ShouldBe("lädt das Modell");
        loading.Managed.ShouldBeTrue();
    }

    [Fact]
    public async Task Stop_ends_only_what_the_hub_has_started()
    {
        // E2 a.
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        await AddAsync(hub, client);
        hub.Probe.Ollama(Local);
        (await OnlyAsync(client, "ollama")).State.ShouldBe(SourceState.Running);

        var error = await FailsAsync(() => client.StopSourceAsync("ollama", Cancel));

        error.Code.ShouldBe(ErrorCodes.SourceControl);
        error.Data!.Value.GetProperty("reason").GetString()!.ShouldContain("nicht gestartet");
        hub.Processes.Terminated.ShouldBeEmpty();
        (await client.ListSourcesAsync(Cancel)).ShouldHaveSingleItem().State.ShouldBe(SourceState.Running);
    }

    [Fact]
    public async Task Stop_ends_the_process_and_the_source_is_stopped()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        await AddAsync(hub, client);
        await client.StartSourceAsync("ollama", Cancel);
        hub.Probe.Ollama(Local);
        (await OnlyAsync(client, "ollama")).State.ShouldBe(SourceState.Running);
        hub.Probe.Silence(Local);

        var stopped = await client.StopSourceAsync("ollama", Cancel);

        stopped.State.ShouldBe(SourceState.Stopped);
        stopped.Managed.ShouldBeFalse();
        stopped.Models.ShouldBeEmpty();
        hub.Processes.Terminated.ShouldBe([hub.Processes.Started[0].Pid]);
        (await hub.Notifications.WaitForSourceAsync(s => s.State == SourceState.Stopped)).Managed.ShouldBeFalse();
        (await FailsAsync(() => client.StopSourceAsync("ollama", Cancel))).Code.ShouldBe(ErrorCodes.SourceControl);
    }

    [Fact]
    public async Task While_the_hub_runs_a_source_only_its_name_can_change_and_it_cannot_be_removed()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        await AddAsync(hub, client);
        await client.StartSourceAsync("ollama", Cancel);

        var moved = await FailsAsync(() => client.UpdateSourceAsync(
            new SourceUpdateParams("ollama", Endpoint: "http://127.0.0.1:11435"), Cancel));
        var other = await FailsAsync(() => client.UpdateSourceAsync(new SourceUpdateParams("ollama", Arguments: ["run"]), Cancel));
        var removed = await FailsAsync(() => client.RemoveSourceAsync("ollama", Cancel));
        var renamed = await client.UpdateSourceAsync(new SourceUpdateParams("ollama", Name: "Ollama hier"), Cancel);

        moved.Code.ShouldBe(ErrorCodes.SourceControl);
        other.Code.ShouldBe(ErrorCodes.SourceControl);
        removed.Code.ShouldBe(ErrorCodes.SourceControl);
        renamed.Name.ShouldBe("Ollama hier");
        renamed.Id.ShouldBe("ollama");
        renamed.Endpoint.ShouldBe(Local);
        renamed.Managed.ShouldBeTrue();
        hub.Processes.Terminated.ShouldBeEmpty();
    }

    [Fact]
    public async Task Update_changes_what_the_user_set_and_a_new_address_forgets_the_old_state()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        await AddAsync(hub, client);
        await client.AddSourceAsync(new SourceAddParams("strata", "Strata", "http://127.0.0.1:8787"), Cancel);
        hub.Probe.Ollama(Local);
        (await OnlyAsync(client, "ollama")).State.ShouldBe(SourceState.Running);

        var moved = await client.UpdateSourceAsync(
            new SourceUpdateParams("ollama", Endpoint: "http://localhost:11500/", Program: string.Empty, Arguments: []), Cancel);

        moved.Endpoint.ShouldBe("http://localhost:11500");
        moved.Program.ShouldBeNull();
        moved.Arguments.ShouldBeEmpty();
        moved.State.ShouldBe(SourceState.Unknown);
        moved.Models.ShouldBeEmpty();
        moved.Version.ShouldBeNull();

        var taken = await FailsAsync(() => client.UpdateSourceAsync(
            new SourceUpdateParams("ollama", Endpoint: "http://127.0.0.1:8787"), Cancel));
        taken.Code.ShouldBe(ErrorCodes.SourceInvalid);
        taken.Data!.Value.GetProperty("field").GetString().ShouldBe("endpoint");
        var secret = await FailsAsync(() => client.UpdateSourceAsync(
            new SourceUpdateParams("ollama", Arguments: ["--hf-token=abc"]), Cancel));
        secret.Data!.Value.GetProperty("field").GetString().ShouldBe("arguments");
    }

    [Fact]
    public async Task Remove_takes_the_source_from_the_list_and_says_so()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        await AddAsync(hub, client);

        await client.RemoveSourceAsync("ollama", Cancel);

        (await client.ListSourcesAsync(Cancel)).ShouldBeEmpty();
        var notice = await hub.Notifications.WaitForAsync(Methods.SourceRemoved);
        notice.GetProperty("sourceId").GetString().ShouldBe("ollama");
    }

    [Fact]
    public async Task A_source_a_profile_uses_cannot_be_removed()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        await AddAsync(hub, client);
        hub.Hub.Sources.UsedByProfile = id => id == "ollama";

        var error = await FailsAsync(() => client.RemoveSourceAsync("ollama", Cancel));

        error.Code.ShouldBe(ErrorCodes.SourceInvalid);
        (await client.ListSourcesAsync(Cancel)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task An_unknown_source_is_an_error_in_every_call()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        Func<Task>[] calls =
        [
            () => client.RefreshSourcesAsync("fehlt", Cancel),
            () => client.StartSourceAsync("fehlt", Cancel),
            () => client.StopSourceAsync("fehlt", Cancel),
            () => client.RemoveSourceAsync("fehlt", Cancel),
            () => client.UpdateSourceAsync(new SourceUpdateParams("fehlt", Name: "x"), Cancel),
        ];
        foreach (var call in calls)
        {
            var error = await FailsAsync(call);
            error.Code.ShouldBe(ErrorCodes.SourceInvalid);
            error.Message.ShouldBe("Quelle unbekannt: fehlt");
        }
    }

    [Fact]
    public async Task Sources_survive_a_restart_with_what_the_user_set_and_nothing_else()
    {
        var dataDir = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        try
        {
            var program = Program(dataDir);
            await using (var first = new HubFixture(dataDir))
            {
                var client = await first.ConnectAsync();
                await client.AddSourceAsync(
                    new SourceAddParams("llama-server", "Qwen lokal", "http://127.0.0.1:8080", program, ["-m", "qwen.gguf"]), Cancel);
                first.Probe.Answer("http://127.0.0.1:8080", "/health", 200, """{"status":"ok"}""")
                    .Answer("http://127.0.0.1:8080", "/v1/models", 200, """{"data":[{"id":"qwen.gguf"}]}""");
                (await OnlyAsync(client, "qwen-lokal")).Models.Count.ShouldBe(1);
            }

            // Der zweite Dienst sieht eine stumme Quelle: Zustand und Modelle lagen nie in der Ablage.
            await using var second = new HubFixture(dataDir);
            var again = await second.ConnectAsync();

            var source = (await again.ListSourcesAsync(Cancel)).ShouldHaveSingleItem();

            source.Id.ShouldBe("qwen-lokal");
            source.Kind.ShouldBe("llama-server");
            source.Name.ShouldBe("Qwen lokal");
            source.Endpoint.ShouldBe("http://127.0.0.1:8080");
            source.Program.ShouldBe(program);
            source.Arguments.ShouldBe(["-m", "qwen.gguf"]);
            source.Apis.Count.ShouldBe(3);
            source.State.ShouldBe(SourceState.Stopped);
            source.Models.ShouldBeEmpty();
            source.Managed.ShouldBeFalse();
        }
        finally
        {
            Discard(dataDir);
        }
    }

    [Fact]
    public async Task A_source_the_hub_started_outlives_the_service_and_is_its_own_again_afterwards()
    {
        // E3 a.
        var dataDir = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        try
        {
            var probe = new FakeSourceProbe().Ollama(Local);
            FakeSourceProcesses processes;
            await using (var first = new HubFixture(dataDir, probe: probe))
            {
                processes = first.Processes;
                var client = await first.ConnectAsync();
                probe.Silence(Local);
                await client.AddSourceAsync(new SourceAddParams("ollama", "Ollama", Local, Program(dataDir), ["serve"]), Cancel);
                await client.StartSourceAsync("ollama", Cancel);
                probe.Ollama(Local);
            }

            processes.Terminated.ShouldBeEmpty();

            await using var second = new HubFixture(dataDir, probe: probe, processes: processes);
            var again = await second.ConnectAsync();

            var source = (await again.ListSourcesAsync(Cancel)).ShouldHaveSingleItem();

            source.State.ShouldBe(SourceState.Running);
            source.Managed.ShouldBeTrue();
            (await again.StopSourceAsync("ollama", Cancel)).Managed.ShouldBeFalse();
            processes.Terminated.ShouldBe([processes.Started[0].Pid]);
        }
        finally
        {
            Discard(dataDir);
        }
    }

    [Fact]
    public async Task A_process_that_ended_while_the_service_was_away_is_no_longer_the_hubs()
    {
        var dataDir = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        try
        {
            FakeSourceProcesses processes;
            await using (var first = new HubFixture(dataDir))
            {
                processes = first.Processes;
                var client = await first.ConnectAsync();
                await client.AddSourceAsync(new SourceAddParams("ollama", "Ollama", Local, Program(dataDir), ["serve"]), Cancel);
                await client.StartSourceAsync("ollama", Cancel);
            }

            processes.Exit(processes.Started[0].Pid);

            await using var second = new HubFixture(dataDir, processes: processes);
            var again = await second.ConnectAsync();

            var source = (await again.ListSourcesAsync(Cancel)).ShouldHaveSingleItem();

            source.Managed.ShouldBeFalse();
            source.State.ShouldBe(SourceState.Stopped);
            (await FailsAsync(() => again.StopSourceAsync("ollama", Cancel))).Code.ShouldBe(ErrorCodes.SourceControl);
        }
        finally
        {
            Discard(dataDir);
        }
    }

    [Fact]
    public async Task The_log_of_the_service_names_the_start_but_never_the_arguments()
    {
        // Argumente können einen Pfad oder eine Einstellung des Nutzers tragen; ins Protokoll gehören Ereignisse.
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        await client.AddSourceAsync(
            new SourceAddParams("llama-server", "Lokal", "http://127.0.0.1:8080", Program(hub.DataDir), ["-m", "privat-modell.gguf"]), Cancel);

        await client.StartSourceAsync("lokal", Cancel);

        var log = await File.ReadAllTextAsync(Path.Combine(hub.DataDir, "logs", "dienst.log"), Cancel);
        log.ShouldContain("Quelle lokal gestartet");
        log.ShouldNotContain("privat-modell");
    }
}
