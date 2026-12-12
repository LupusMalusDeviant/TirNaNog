using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Microsoft.Data.Sqlite;
using TirNaNog.Adapters;
using TirNaNog.Core;
using TirNaNog.Dienst;
using TirNaNog.Protocol;
using TirNaNog.Pty;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für den gespeicherten Schlüssel beim Start einer Sitzung, gegen Vertrag 0009, Regeln 4 bis 7 und 10:
/// am ganzen Dienst, mit Attrappen statt Programmen – gestartet wird nichts. Die CLI „beispiel" ist erfunden.
/// Schlüssel und Passwörter sind erfunden und entstehen zur Laufzeit; jeder Test hat seinen eigenen
/// Datenordner.
/// </summary>
public sealed class SecretLaunchTests
{
    private const string Mammut = "https://api.mammut.example";

    private const string Zweite = "https://api.zweite.example";

    private const string Dritte = "https://api.dritte.example";

    /// <summary>Der Name einer Schlüsselvariable des Nutzers, wie Vertrag 0008, Regel 23 sie kennt.</summary>
    private const string KeyName = "MAMMUT_SCHLUESSEL";

    private const string Model = "qwen3-coder-plus";

    private const string Beispiel = """
        {
          "schema": 1,
          "id": "beispiel",
          "name": "Beispiel-CLI",
          "program": "beispiel",
          "launch": { "arguments": ["chat"] },
          "source": {
            "api": "openai-chat",
            "arguments": ["--model", "{model}"],
            "environment": { "BEISPIEL_ADRESSE": "{base}", "BEISPIEL_ZUGANG": "{key}" }
          }
        }
        """;

    private static readonly string[] All = [SourceApis.Anthropic, SourceApis.OpenAiChat, SourceApis.OpenAiResponses];

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static string Word() => "wort-" + Guid.NewGuid().ToString("N");

    private static string Value() => "wert-" + Guid.NewGuid().ToString("N");

    private static FakeHost Machine() => new FakeHost()
        .Install("claude", "2.1.345 (Claude Code)")
        .Install("codex", "codex-cli 0.177.1")
        .Install("opencode", "2.2.5")
        .Install("beispiel", "Beispiel-CLI 3.14.1")
        .Install("powershell", "5.1");

    private static HubFixture Service(FakeHost? host = null, string? dataDir = null)
    {
        Assert.SkipUnless(AesGcm.IsSupported, "Auf diesem System fehlt AES-GCM; dort gibt es den Speicher nicht (Vertrag 0009).");
        return new HubFixture(dataDir, host ?? Machine());
    }

    private static SourceAddParams Compatible(string name = "Mammut", string endpoint = Mammut, string? keyVariable = null) =>
        new(SourceRules.CompatibleKind, name, endpoint, null, null, null, keyVariable, All, null);

    /// <summary>Eine Quelle im Netz mit einem gespeicherten Schlüssel; der Speicher bleibt offen.</summary>
    private static async Task<(ModelSource Source, string Value, string Word)> KeyedAsync(HubClient client, string? keyVariable = null)
    {
        var source = await client.AddSourceAsync(Compatible(keyVariable: keyVariable), Cancel);
        var word = Word();
        await client.SetSecretsPasswordAsync(word, null, Cancel);
        var value = Value();
        await client.SetSourceKeyAsync(source.Id, value, Cancel);
        return (source, value, word);
    }

    private static Task<Profile> ProfileAsync(HubClient client, string harnessId, string sourceId) =>
        client.CreateProfileAsync(new ProfileCreateParams($"{harnessId} über {sourceId}", harnessId, sourceId, Model), Cancel);

    private static async Task<PtyStart> StartAsync(HubFixture hub, HubClient client, Profile profile)
    {
        profile.Startable.ShouldBeTrue(profile.Reason);
        var before = hub.Ptys.Started.Count;
        await client.CreateSessionAsync(new SessionCreateParams(profile.Id, hub.DataDir, 80, 24), Cancel);
        hub.Ptys.Started.Count.ShouldBe(before + 1);
        return hub.Ptys.Last.Start;
    }

    private static async Task<RpcException> FailsAsync(Func<Task> call) => await Should.ThrowAsync<RpcException>(call);

    /// <summary>Der Wert steht in genau dieser Variable – in keiner anderen, in keinem Argument, nicht im Programm.</summary>
    private static void OnlyIn(PtyStart start, string value, string variable)
    {
        start.Environment[variable].ShouldBe(value);
        start.Environment.Where(e => !string.Equals(e.Key, variable, StringComparison.OrdinalIgnoreCase))
            .ShouldAllBe(e => e.Value == null || !e.Value.Contains(value, StringComparison.Ordinal));
        start.Arguments.ShouldAllBe(a => !a.Contains(value, StringComparison.Ordinal));
        start.Program.ShouldNotContain(value);
    }

    /// <summary>Der Dienst nimmt <c>TIRNANOG_SOURCE_KEY</c> aus der Umgebung dieser Sitzung.</summary>
    private static void Dropped(PtyStart start)
    {
        start.Environment.ShouldContainKey(SecretRules.SourceKeyVariable);
        start.Environment[SecretRules.SourceKeyVariable].ShouldBeNull();
    }

    private static async Task<T> NoticeAsync<T>(HubFixture hub, string method, JsonTypeInfo<T> type, Func<T, bool> predicate)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(HubFixture.Limit);
        while (true)
        {
            foreach (var (name, parameters) in hub.Notifications.All)
            {
                if (name == method && parameters is { } found && found.Deserialize(type) is { } notice && predicate(notice))
                {
                    return notice;
                }
            }

            await Task.Delay(15, timeout.Token);
        }
    }

    /// <summary>Die Dateien unter diesem Ordner, in denen der Wert steht; geprüft wird in UTF-8 und UTF-16.</summary>
    private static List<string> FilesHolding(string folder, string value)
    {
        var hits = new List<string>();
        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            byte[] bytes;
            using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                bytes = new byte[stream.Length];
                stream.ReadExactly(bytes);
            }

            if (Encoding.UTF8.GetString(bytes).Contains(value, StringComparison.Ordinal)
                || Encoding.Unicode.GetString(bytes).Contains(value, StringComparison.Ordinal))
            {
                hits.Add(file);
            }
        }

        return hits;
    }

    private static void Sql(string folder, string sql)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(folder, "tirnanog.db"),
            Pooling = false,
        }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static void Drop(string folder)
    {
        try
        {
            Directory.Delete(folder, recursive: true);
        }
        catch (IOException)
        {
            // SQLite gibt die Datei unter Windows manchmal erst nach dem Test frei; der Ordner ist ein Wegwerfordner.
        }
    }

    [Fact]
    public async Task The_stored_key_reaches_claude_under_its_own_name_and_stands_nowhere_else()
    {
        await using var hub = Service();
        var client = await hub.ConnectAsync();
        var (source, value, _) = await KeyedAsync(client);
        var profile = await ProfileAsync(client, "claude", source.Id);

        var start = await StartAsync(hub, client, profile);

        // Claude Code braucht den Wert unter eigenem Namen: der Dienst setzt ihn für diesen einen Prozess.
        OnlyIn(start, value, ClaudeAdapter.LoginVariable);
        Dropped(start);
        start.Environment["ANTHROPIC_BASE_URL"].ShouldBe(Mammut);
        start.ToString().ShouldNotContain(value);

        // Keine Antwort, keine Mitteilung, keine Datei unter dem Datenordner.
        string[] answers =
        [
            .. (await client.ListSourcesAsync(Cancel)).Select(s => JsonSerializer.Serialize(s, ProtocolJson.Default.ModelSource)),
            .. (await client.ListProfilesAsync(Cancel)).Select(p => JsonSerializer.Serialize(p, ProtocolJson.Default.Profile)),
            .. (await client.ListSessionsAsync(true, Cancel)).Select(s => JsonSerializer.Serialize(s, ProtocolJson.Default.Session)),
        ];
        answers.ShouldAllBe(a => !a.Contains(value, StringComparison.Ordinal));
        hub.Notifications.All.ShouldAllBe(n => n.Params == null || !n.Params.Value.GetRawText().Contains(value, StringComparison.Ordinal));
        FilesHolding(hub.DataDir, value).ShouldBeEmpty();
        FilesHolding(hub.DataDir, source.Id).ShouldNotBeEmpty();
    }

    [Fact]
    public async Task The_stored_key_goes_before_the_variable_and_without_it_the_variable_counts_again()
    {
        var host = Machine();
        var fromVariable = Value();
        host.Variables[KeyName] = fromVariable;
        await using var hub = Service(host);
        var client = await hub.ConnectAsync();
        var (source, stored, _) = await KeyedAsync(client, KeyName);
        var profile = await ProfileAsync(client, "claude", source.Id);

        var first = await StartAsync(hub, client, profile);
        await client.ClearSourceKeyAsync(source.Id, Cancel);
        var second = await StartAsync(hub, client, profile);

        OnlyIn(first, stored, ClaudeAdapter.LoginVariable);
        OnlyIn(second, fromVariable, ClaudeAdapter.LoginVariable);
        second.Environment.Values.ShouldAllBe(v => v == null || !v.Contains(stored, StringComparison.Ordinal));
        Dropped(first);
        Dropped(second);
    }

    [Theory]
    [InlineData("codex")]
    [InlineData("opencode")]
    public async Task A_cli_that_reads_the_variable_itself_gets_the_fixed_name_and_the_service_sets_it(string harnessId)
    {
        var host = Machine();
        host.Variables[KeyName] = Value();
        await using var hub = Service(host);
        var client = await hub.ConnectAsync();
        var (source, value, _) = await KeyedAsync(client, KeyName);
        var profile = await ProfileAsync(client, harnessId, source.Id);

        var start = await StartAsync(hub, client, profile);

        OnlyIn(start, value, SecretRules.SourceKeyVariable);
        string[] given = [.. start.Arguments, .. start.Environment.Values.Select(v => v ?? string.Empty)];
        given.ShouldContain(text =>
            text.Contains($"'{SecretRules.SourceKeyVariable}'", StringComparison.Ordinal)
            || text.Contains($"{{env:{SecretRules.SourceKeyVariable}}}", StringComparison.Ordinal));

        // Die Variable des Nutzers gilt nicht mehr: die CLI bekommt ihren Namen nicht.
        given.ShouldAllBe(text => !text.Contains(KeyName, StringComparison.Ordinal));
        start.Environment.GetValueOrDefault(ClaudeAdapter.LoginVariable).ShouldBeNull();
        FilesHolding(hub.DataDir, value).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_described_cli_gets_the_stored_key_where_its_description_says_key()
    {
        await using var hub = Service();
        var client = await hub.ConnectAsync();
        await client.DescribeHarnessAsync(Beispiel, Cancel);
        var (source, value, _) = await KeyedAsync(client);
        var profile = await ProfileAsync(client, "beispiel", source.Id);

        var start = await StartAsync(hub, client, profile);

        OnlyIn(start, value, "BEISPIEL_ZUGANG");
        Dropped(start);
        start.Environment["BEISPIEL_ADRESSE"].ShouldBe(Mammut + SourceRules.DefaultBasePath);
    }

    [Fact]
    public async Task The_fixed_name_falls_out_of_every_session_that_is_not_bound_to_a_stored_key()
    {
        var host = Machine();
        var stray = Value();
        host.Variables[SecretRules.SourceKeyVariable] = stray;
        host.Variables[KeyName] = Value();
        await using var hub = Service(host);
        var client = await hub.ConnectAsync();
        var (keyed, value, _) = await KeyedAsync(client);
        var bare = await client.AddSourceAsync(Compatible("Zweite", Zweite), Cancel);
        var named = await client.AddSourceAsync(Compatible("Dritte", Dritte, KeyName), Cancel);

        // Ohne Quelle, an einer Quelle ohne Schlüssel und an einer mit der Variable des Nutzers.
        await hub.CreateAsync(client);
        var withoutSource = hub.Ptys.Last.Start;
        var atBare = await StartAsync(hub, client, await ProfileAsync(client, "claude", bare.Id));
        var atNamed = await StartAsync(hub, client, await ProfileAsync(client, "codex", named.Id));
        var atKeyed = await StartAsync(hub, client, await ProfileAsync(client, "codex", keyed.Id));

        foreach (var start in new[] { withoutSource, atBare, atNamed })
        {
            Dropped(start);
            string[] given = [.. start.Arguments, .. start.Environment.Values.Select(v => v ?? string.Empty)];
            given.ShouldAllBe(text => !text.Contains(value, StringComparison.Ordinal));
            given.ShouldAllBe(text => !text.Contains(stray, StringComparison.Ordinal));
        }

        atNamed.Arguments.ShouldContain(a => a.Contains($"'{KeyName}'", StringComparison.Ordinal));
        OnlyIn(atKeyed, value, SecretRules.SourceKeyVariable);
    }

    [Fact]
    public async Task At_a_locked_store_the_profile_is_not_startable_and_says_why_while_the_rest_keeps_working()
    {
        await using var hub = Service();
        var client = await hub.ConnectAsync();
        var (source, value, word) = await KeyedAsync(client);
        var profile = await ProfileAsync(client, "claude", source.Id);
        var parameters = new SessionCreateParams(profile.Id, hub.DataDir, 80, 24);

        await client.LockSecretsAsync(Cancel);

        var reason = ProfileManager.KeyLocked("Mammut");
        var locked = (await client.ListProfilesAsync(Cancel)).Single(p => p.Id == profile.Id);
        locked.Startable.ShouldBeFalse();
        locked.Reason.ShouldBe(reason);

        // Daran erkennt die Oberfläche, dass der Start nur das Passwort braucht.
        SecretRules.WaitsForUnlock(locked.Reason).ShouldBeTrue();
        await NoticeAsync(hub, Methods.ProfileChanged, ProtocolJson.Default.Profile, p => p.Id == profile.Id && p.Reason == reason);
        var refused = await FailsAsync(() => client.CreateSessionAsync(parameters, Cancel));
        refused.Code.ShouldBe(ErrorCodes.ProfileNotStartable);
        refused.Message.ShouldBe(reason);
        SecretRules.WaitsForUnlock(refused.Message).ShouldBeTrue();
        hub.Ptys.Started.ShouldBeEmpty();

        // Regel 10: alles andere läuft, auch ein Profil ohne Quelle.
        await hub.CreateAsync(client);
        hub.Ptys.Started.Count.ShouldBe(1);

        await client.UnlockSecretsAsync(word, Cancel);
        await NoticeAsync(hub, Methods.ProfileChanged, ProtocolJson.Default.Profile, p => p.Id == profile.Id && p.Startable && p.Reason == null);
        var open = (await client.ListProfilesAsync(Cancel)).Single(p => p.Id == profile.Id);
        OnlyIn(await StartAsync(hub, client, open), value, ClaudeAdapter.LoginVariable);
    }

    [Fact]
    public async Task A_source_saved_with_a_variable_that_later_joined_the_guard_stays_and_keeps_its_id()
    {
        var dataDir = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        try
        {
            string sourceId;
            await using (var first = Service(dataDir: dataDir))
            {
                var client = await first.ConnectAsync();
                (var source, _, _) = await KeyedAsync(client, KeyName);
                sourceId = source.Id;
            }

            // So lag eine Quelle in der Ablage, solange der Name als Schlüsselvariable noch ging.
            Sql(dataDir, $"UPDATE sources SET json = replace(json, '{KeyName}', '{ClaudeAdapter.LoginVariable}')");
            await using var hub = Service(dataDir: dataDir);
            var again = await hub.ConnectAsync();

            var kept = (await again.ListSourcesAsync(Cancel)).Single();
            kept.Id.ShouldBe(sourceId);
            kept.KeyVariable.ShouldBe(ClaudeAdapter.LoginVariable);
            kept.Key.ShouldBe(SourceKeyOrigin.Store);

            // Die Kennung ist vergeben: eine zweite Quelle gleichen Namens bekommt weder sie noch den Schlüssel.
            var second = await again.AddSourceAsync(Compatible(endpoint: Zweite), Cancel);
            second.Id.ShouldNotBe(sourceId);
            second.Key.ShouldBe(SourceKeyOrigin.None);

            // Neu eintragen lässt sich der Name nicht mehr.
            var refused = await FailsAsync(() => again.AddSourceAsync(Compatible("Dritte", Dritte, ClaudeAdapter.LoginVariable), Cancel));
            refused.Message.ShouldContain(ClaudeAdapter.LoginVariable);
        }
        finally
        {
            Drop(dataDir);
        }
    }

    [Fact]
    public async Task A_stored_key_that_cannot_be_read_stops_the_start_until_it_is_entered_again()
    {
        var dataDir = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        try
        {
            string word, sourceId, profileId;
            await using (var first = Service(dataDir: dataDir))
            {
                var client = await first.ConnectAsync();
                (var source, _, word) = await KeyedAsync(client);
                sourceId = source.Id;
                profileId = (await ProfileAsync(client, "claude", sourceId)).Id;
            }

            Sql(dataDir, "UPDATE source_keys SET value = zeroblob(length(value))");
            await using var hub = Service(dataDir: dataDir);
            var again = await hub.ConnectAsync();
            await again.UnlockSecretsAsync(word, Cancel);

            var reason = ProfileManager.KeyUnreadable("Mammut");
            (await again.ListSourcesAsync(Cancel)).Single().KeyProblem.ShouldBe(SecretRules.UnreadableProblem);
            var broken = (await again.ListProfilesAsync(Cancel)).Single(p => p.Id == profileId);
            broken.Startable.ShouldBeFalse();
            broken.Reason.ShouldBe(reason);
            var refused = await FailsAsync(() => again.CreateSessionAsync(new SessionCreateParams(profileId, hub.DataDir, 80, 24), Cancel));
            refused.Code.ShouldBe(ErrorCodes.ProfileNotStartable);
            refused.Message.ShouldBe(reason);
            hub.Ptys.Started.ShouldBeEmpty();

            var fresh = Value();
            await again.SetSourceKeyAsync(sourceId, fresh, Cancel);
            var mended = (await again.ListProfilesAsync(Cancel)).Single(p => p.Id == profileId);
            OnlyIn(await StartAsync(hub, again, mended), fresh, ClaudeAdapter.LoginVariable);
        }
        finally
        {
            Drop(dataDir);
        }
    }

    [Fact]
    public void Only_a_cli_that_reads_the_variable_itself_says_so_and_no_adapter_gets_more_than_the_name()
    {
        var adapters = AdapterCatalog.Create(new FakeHost());
        var keyed = new SourceInfo(SourceRules.CompatibleKind, new Uri(Mammut), All, SourceRules.DefaultBasePath, SecretRules.SourceKeyVariable);
        var open = keyed with { KeyVariable = null };

        foreach (var id in new[] { "codex", "opencode" })
        {
            var adapter = adapters.Single(a => a.Id == id);
            var binding = adapter.Bind(keyed, Model).ShouldNotBeNull();
            binding.ReadsKeyVariable.ShouldBeTrue(id);
            binding.Secrets.ShouldBeEmpty(id);
            adapter.Bind(open, Model).ShouldNotBeNull().ReadsKeyVariable.ShouldBeFalse(id);
        }

        var claude = adapters.Single(a => a.Id == "claude").Bind(keyed, Model).ShouldNotBeNull();
        claude.ReadsKeyVariable.ShouldBeFalse();
        claude.Secrets.ShouldBe(new Dictionary<string, string> { [ClaudeAdapter.LoginVariable] = SecretRules.SourceKeyVariable });
    }
}
