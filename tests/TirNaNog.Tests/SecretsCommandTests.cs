using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using TirNaNog.Adapters;
using TirNaNog.Core;
using TirNaNog.Protocol;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für die Befehle <c>secrets</c> und <c>source key</c> und die Spalte SCHLÜSSEL in <c>source ls</c>,
/// gegen Vertrag 0009, „Befehlszeile". Der Dienst läuft mit Attrappen in einem eigenen Datenordner; das
/// Terminal ist eine Attrappe, die Fragen festhält und Antworten liefert. Schlüssel und Passwörter sind
/// erfunden und entstehen zur Laufzeit.
/// </summary>
public sealed class SecretsCommandTests
{
    private const string Mammut = "https://api.mammut.example";

    private const string KeyName = "MAMMUT_SCHLUESSEL";

    private const string Model = "qwen3-coder-plus";

    private static readonly string[] All = [SourceApis.Anthropic, SourceApis.OpenAiChat, SourceApis.OpenAiResponses];

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static string Word() => "wort-" + Guid.NewGuid().ToString("N");

    private static string Value() => "wert-" + Guid.NewGuid().ToString("N");

    private static HubFixture Service(FakeHost? host = null)
    {
        Assert.SkipUnless(AesGcm.IsSupported, "Auf diesem System fehlt AES-GCM; dort gibt es den Speicher nicht (Vertrag 0009).");
        return new HubFixture(host: host);
    }

    private static SourceAddParams Compatible(string name = "Mammut", string endpoint = Mammut, string? keyVariable = null) =>
        new(SourceRules.CompatibleKind, name, endpoint, null, null, null, keyVariable, All, null);

    /// <summary>Ein Aufruf ohne Terminal: die Standardeingabe liefert diesen Text.</summary>
    private static CliHost Piped(HubFixture hub, string text) =>
        CliRunner.HostFor(hub) with { Input = new StringReader(text), InputRedirected = true };

    private static Task<(ExitCode Code, string Out, string Err)> RunAsync(CliHost host, params string[] args) =>
        CliRunner.RunAsync(host, args);

    private static async Task<SecretStoreStatus> StatusAsync(HubFixture hub) =>
        await (await hub.ConnectAsync(new NotificationLog())).SecretsStatusAsync(Cancel);

    /// <summary>Ein offener Speicher mit diesem Passwort, angelegt am Dienst vorbei an der Befehlszeile.</summary>
    private static async Task<(HubClient Client, string Word)> OpenStoreAsync(HubFixture hub)
    {
        var client = await hub.ConnectAsync();
        var word = Word();
        await client.SetSecretsPasswordAsync(word, null, Cancel);
        return (client, word);
    }

    [Fact]
    public void The_help_names_the_commands_for_the_key_store()
    {
        Cli.Usage.ShouldContain("tirnanog secrets [password | unlock | lock | reset [--yes]]");
        Cli.Usage.ShouldContain("tirnanog source ls | start <quelle> | stop <quelle> | key <quelle> [--clear]");
    }

    [Theory]
    [InlineData("secrets", "gibts-nicht")]
    [InlineData("secrets", "lock", "zu-viel")]
    [InlineData("secrets", "--unbekannt")]
    [InlineData("secrets", "--yes")]
    [InlineData("secrets", "lock", "--yes")]
    [InlineData("secrets", "reset", "--json")]
    [InlineData("source", "key")]
    [InlineData("source", "ls", "--clear")]
    [InlineData("source", "start", "mammut", "--clear")]
    public async Task Wrong_calls_exit_with_usage_and_reach_no_service(params string[] args)
    {
        var (code, output, error) = await RunAsync(CliRunner.HostWithoutService(), args);

        code.ShouldBe(ExitCode.Usage);
        output.ShouldBeEmpty();
        error.ShouldNotBeEmpty();
    }

    [Theory]
    [InlineData("secrets", "unlock")]
    [InlineData("secrets", "password")]
    [InlineData("source", "key", "mammut")]
    public async Task A_key_or_password_as_an_argument_is_refused_with_usage_and_not_repeated(params string[] args)
    {
        var secret = Value();

        var (code, output, error) = await RunAsync(CliRunner.HostWithoutService(), [.. args, secret]);

        code.ShouldBe(ExitCode.Usage);
        output.ShouldBeEmpty();
        error.ShouldContain("gehört nicht auf die Befehlszeile");
        error.ShouldNotContain(secret);
    }

    [Theory]
    [InlineData("password", "secrets", "unlock")]
    [InlineData("password", "secrets", "password")]
    [InlineData("key", "source", "key", "mammut")]
    [InlineData("token", "ls")]
    public async Task A_value_behind_an_unknown_option_is_not_repeated_either(string option, params string[] args)
    {
        var secret = Value();

        var joined = await RunAsync(CliRunner.HostWithoutService(), [.. args, $"--{option}={secret}"]);
        var apart = await RunAsync(CliRunner.HostWithoutService(), [.. args, $"--{option}", secret]);

        foreach (var (code, output, error) in (IEnumerable<(ExitCode, string, string)>)[joined, apart])
        {
            code.ShouldBe(ExitCode.Usage);
            output.ShouldBeEmpty();
            error.ShouldContain($"--{option}");
            error.ShouldNotContain(secret);
        }
    }

    [Fact]
    public async Task Secrets_shows_the_state_and_what_to_do_next()
    {
        await using var hub = Service();
        var host = CliRunner.HostFor(hub);

        var none = await RunAsync(host, "secrets");
        var (client, _) = await OpenStoreAsync(hub);
        var source = await client.AddSourceAsync(Compatible(), Cancel);
        await client.SetSourceKeyAsync(source.Id, Value(), Cancel);
        var open = await RunAsync(host, "secrets");
        var locking = await RunAsync(host, "secrets", "lock");
        var locked = await RunAsync(host, "secrets");
        var raw = await RunAsync(host, "secrets", "--json");

        none.Code.ShouldBe(ExitCode.Ok);
        none.Out.Trim().ShouldBe("Schlüsselspeicher: noch nicht angelegt. Anlegen mit: tirnanog secrets password");
        open.Out.Trim().ShouldBe("Schlüsselspeicher: offen, 1 Schlüssel.");
        locking.Code.ShouldBe(ExitCode.Ok);
        locking.Out.Trim().ShouldBe("Schlüsselspeicher zu, 1 Schlüssel.");
        locked.Out.Trim().ShouldBe("Schlüsselspeicher: zu, 1 Schlüssel. Aufschließen mit: tirnanog secrets unlock");
        JsonSerializer.Deserialize(raw.Out, ProtocolJson.Default.SecretStoreStatus)
            .ShouldBe(new SecretStoreStatus(SecretStoreState.Locked, 1));
    }

    [Fact]
    public async Task At_the_terminal_a_new_password_is_asked_twice_and_never_shown()
    {
        await using var hub = Service();
        var word = Word();
        var keyboard = new Keyboard(word, word);

        var (code, output, error) = await RunAsync(keyboard.At(hub), "secrets", "password");

        code.ShouldBe(ExitCode.Ok, error);
        output.ShouldContain("Schlüsselspeicher angelegt; er ist offen.");
        keyboard.Asked.Count.ShouldBe(2);
        keyboard.Asked[1].ShouldBe("Neues Passwort wiederholen: ");
        (output + error + string.Concat(keyboard.Asked)).ShouldNotContain(word);
        (await StatusAsync(hub)).ShouldBe(new SecretStoreStatus(SecretStoreState.Open, 0));
    }

    [Fact]
    public async Task Two_different_entries_or_a_short_password_change_nothing_and_are_not_repeated()
    {
        await using var hub = Service();
        var first = Word();
        var second = Word();
        var tooShort = Guid.NewGuid().ToString("N")[..8];

        var differing = await RunAsync(new Keyboard(first, second).At(hub), "secrets", "password");
        var brief = await RunAsync(new Keyboard(tooShort, tooShort).At(hub), "secrets", "password");
        var nothing = await RunAsync(CliRunner.HostFor(hub), "secrets", "password");

        differing.Code.ShouldBe(ExitCode.Failed);
        differing.Err.ShouldContain("stimmen nicht überein");
        brief.Code.ShouldBe(ExitCode.Failed);
        brief.Err.ShouldContain(SecretRules.MinPasswordLength.ToString(System.Globalization.CultureInfo.InvariantCulture));
        nothing.Code.ShouldBe(ExitCode.Failed);
        nothing.Err.ShouldContain(Commands.Secrets.NoInput);
        var shown = differing.Out + differing.Err + brief.Out + brief.Err;
        shown.ShouldNotContain(first);
        shown.ShouldNotContain(second);
        shown.ShouldNotContain(tooShort);
        (await StatusAsync(hub)).State.ShouldBe(SecretStoreState.None);
    }

    [Fact]
    public async Task Without_a_terminal_the_password_comes_as_a_line_and_a_change_takes_the_old_one_first()
    {
        await using var hub = Service();
        var old = Word();
        var next = Word();

        var created = await RunAsync(Piped(hub, old + "\r\n"), "secrets", "password");
        var changed = await RunAsync(Piped(hub, old + "\n" + next + "\n"), "secrets", "password");

        created.Code.ShouldBe(ExitCode.Ok, created.Err);
        changed.Code.ShouldBe(ExitCode.Ok, changed.Err);
        changed.Out.Trim().ShouldBe("Passwort geändert; der Schlüsselspeicher ist offen.");
        var client = await hub.ConnectAsync();
        await client.LockSecretsAsync(Cancel);
        (await Should.ThrowAsync<RpcException>(() => client.UnlockSecretsAsync(old, Cancel))).Code.ShouldBe(ErrorCodes.SecretStore);
        (await client.UnlockSecretsAsync(next, Cancel)).State.ShouldBe(SecretStoreState.Open);
        (created.Out + created.Err + changed.Out + changed.Err).ShouldNotContain(old);
        (changed.Out + changed.Err).ShouldNotContain(next);
    }

    [Fact]
    public async Task Unlock_asks_for_the_password_and_says_what_happened()
    {
        await using var hub = Service();
        var host = CliRunner.HostFor(hub);

        var none = await RunAsync(new Keyboard(Word()).At(hub), "secrets", "unlock");
        var (client, word) = await OpenStoreAsync(hub);
        var already = new Keyboard(word);
        var open = await RunAsync(already.At(hub), "secrets", "unlock");
        await client.LockSecretsAsync(Cancel);
        var guess = Word();
        var wrong = await RunAsync(new Keyboard(guess).At(hub), "secrets", "unlock");
        var asked = new Keyboard(word);
        var right = await RunAsync(asked.At(hub), "secrets", "unlock");
        var withoutInput = await RunAsync(host, "secrets", "unlock");

        none.Code.ShouldBe(ExitCode.Failed);
        none.Err.ShouldContain("tirnanog secrets password");
        open.Code.ShouldBe(ExitCode.Ok);
        open.Out.Trim().ShouldBe("Der Schlüsselspeicher ist schon offen.");
        already.Asked.ShouldBeEmpty();
        wrong.Code.ShouldBe(ExitCode.Failed);
        wrong.Err.Trim().ShouldBe("secrets unlock: Das Passwort stimmt nicht.");
        right.Code.ShouldBe(ExitCode.Ok, right.Err);
        right.Out.Trim().ShouldBe("Schlüsselspeicher offen, kein Schlüssel.");
        asked.Asked.ShouldBe([Commands.SecretInput.PasswordQuestion]);

        // Schon offen: der Befehl fragt nicht und braucht deshalb auch keine Eingabe.
        withoutInput.Code.ShouldBe(ExitCode.Ok);
        (wrong.Out + wrong.Err + right.Out + right.Err).ShouldNotContain(word);
        (wrong.Out + wrong.Err).ShouldNotContain(guess);
    }

    [Fact]
    public async Task Reset_asks_first_and_empties_only_after_a_yes()
    {
        await using var hub = Service();
        var (client, _) = await OpenStoreAsync(hub);
        var source = await client.AddSourceAsync(Compatible(), Cancel);
        await client.SetSourceKeyAsync(source.Id, Value(), Cancel);
        var filled = new SecretStoreStatus(SecretStoreState.Open, 1);

        var piped = await RunAsync(Piped(hub, "j\n"), "secrets", "reset");
        (await StatusAsync(hub)).ShouldBe(filled);
        var declined = await RunAsync(CliRunner.HostFor(hub) with { Input = new StringReader("n\n") }, "secrets", "reset");
        (await StatusAsync(hub)).ShouldBe(filled);
        var confirmed = await RunAsync(CliRunner.HostFor(hub) with { Input = new StringReader("j\n") }, "secrets", "reset");
        var emptied = await StatusAsync(hub);
        var again = await RunAsync(Piped(hub, string.Empty), "secrets", "reset", "--yes");

        piped.Code.ShouldBe(ExitCode.Failed);
        piped.Err.ShouldContain("braucht das --yes");
        declined.Code.ShouldBe(ExitCode.Ok);
        declined.Out.ShouldContain("Das löscht alle gespeicherten Schlüssel (1) und das Passwort");
        declined.Out.ShouldContain("Nichts geleert.");
        confirmed.Code.ShouldBe(ExitCode.Ok, confirmed.Err);
        confirmed.Out.ShouldContain("Schlüsselspeicher geleert.");
        emptied.ShouldBe(new SecretStoreStatus(SecretStoreState.None, 0));
        again.Code.ShouldBe(ExitCode.Ok);
        again.Out.Trim().ShouldBe("Es gibt keinen Schlüsselspeicher; nichts zu leeren.");
    }

    [Fact]
    public async Task Reset_with_yes_empties_a_locked_store_without_asking()
    {
        await using var hub = Service();
        var (client, _) = await OpenStoreAsync(hub);
        await client.LockSecretsAsync(Cancel);

        var (code, output, error) = await RunAsync(Piped(hub, string.Empty), "secrets", "reset", "--yes", "--json");

        code.ShouldBe(ExitCode.Ok, error);
        JsonSerializer.Deserialize(output, ProtocolJson.Default.SecretStoreStatus).ShouldBe(new SecretStoreStatus(SecretStoreState.None, 0));
    }

    [Fact]
    public async Task At_the_terminal_source_key_asks_hidden_and_stores_the_key()
    {
        await using var hub = Service();
        var (client, _) = await OpenStoreAsync(hub);
        await client.AddSourceAsync(Compatible(), Cancel);
        var value = Value();
        var keyboard = new Keyboard(value);

        var (code, output, error) = await RunAsync(keyboard.At(hub), "source", "key", "mammut");

        code.ShouldBe(ExitCode.Ok, error);
        output.Trim().ShouldBe("mammut  Schlüssel gespeichert");
        keyboard.Asked.ShouldBe(["Schlüssel für mammut (wird nicht angezeigt): "]);
        (output + error).ShouldNotContain(value);
        (await client.ListSourcesAsync(Cancel)).Single().Key.ShouldBe(SourceKeyOrigin.Store);
    }

    [Fact]
    public async Task At_a_locked_store_source_key_asks_for_the_password_first_and_unlocks()
    {
        await using var hub = Service();
        var (client, word) = await OpenStoreAsync(hub);
        await client.AddSourceAsync(Compatible(), Cancel);
        await client.LockSecretsAsync(Cancel);
        var value = Value();
        var keyboard = new Keyboard(word, value);

        var (code, output, error) = await RunAsync(keyboard.At(hub), "source", "key", "mammut");

        code.ShouldBe(ExitCode.Ok, error);
        keyboard.Asked.Count.ShouldBe(2);
        keyboard.Asked[0].ShouldBe(Commands.SecretInput.PasswordQuestion);
        (output + error).ShouldNotContain(word);
        (output + error).ShouldNotContain(value);
        (await StatusAsync(hub)).ShouldBe(new SecretStoreStatus(SecretStoreState.Open, 1));
    }

    [Fact]
    public async Task Without_a_terminal_source_key_takes_one_line_and_the_session_gets_exactly_that_key()
    {
        var machine = new FakeHost().Install("claude", "2.1.345 (Claude Code)").Install("powershell", "5.1");
        await using var hub = Service(machine);
        var (client, _) = await OpenStoreAsync(hub);
        await client.AddSourceAsync(Compatible(), Cancel);
        var value = Value();

        // So kommt es aus einer Pipe der Shell: mit Zeilenende, und was danach steht, gehört nicht dazu.
        var (code, output, error) = await RunAsync(Piped(hub, value + "\r\nzweite Zeile\r\n"), "source", "key", "mammut", "--json");

        code.ShouldBe(ExitCode.Ok, error);
        using var answer = JsonDocument.Parse(output);
        answer.RootElement.GetProperty("key").GetString().ShouldBe("store");
        (output + error).ShouldNotContain(value);
        var profile = await client.CreateProfileAsync(new ProfileCreateParams("Claude über Mammut", "claude", "mammut", Model), Cancel);
        await client.CreateSessionAsync(new SessionCreateParams(profile.Id, hub.DataDir, 80, 24), Cancel);
        hub.Ptys.Last.Start.Environment[ClaudeAdapter.LoginVariable].ShouldBe(value);
    }

    [Fact]
    public async Task Without_a_terminal_a_locked_store_is_not_opened_with_the_line_meant_as_key()
    {
        await using var hub = Service();
        var (client, word) = await OpenStoreAsync(hub);
        await client.AddSourceAsync(Compatible(), Cancel);
        await client.LockSecretsAsync(Cancel);

        var (code, output, error) = await RunAsync(Piped(hub, word + "\n"), "source", "key", "mammut");

        code.ShouldBe(ExitCode.Failed);
        output.ShouldBeEmpty();
        error.ShouldContain("tirnanog secrets unlock");
        error.ShouldNotContain(word);
        (await StatusAsync(hub)).ShouldBe(new SecretStoreStatus(SecretStoreState.Locked, 0));
    }

    [Fact]
    public async Task Source_key_says_what_is_missing_before_it_asks_for_anything()
    {
        await using var hub = Service();
        var client = await hub.ConnectAsync();
        await client.AddSourceAsync(Compatible(), Cancel);
        await client.AddSourceAsync(new SourceAddParams("ollama", "Ollama", "http://127.0.0.1:11434"), Cancel);
        var keyboard = new Keyboard(Value(), Value(), Value());

        var noStore = await RunAsync(keyboard.At(hub), "source", "key", "mammut");
        await client.SetSecretsPasswordAsync(Word(), null, Cancel);
        var unknown = await RunAsync(keyboard.At(hub), "source", "key", "gibt-es-nicht");
        var otherKind = await RunAsync(keyboard.At(hub), "source", "key", "ollama");
        var silent = await RunAsync(CliRunner.HostFor(hub), "source", "key", "mammut");

        noStore.Code.ShouldBe(ExitCode.Failed);
        noStore.Err.ShouldContain("tirnanog secrets password");
        unknown.Code.ShouldBe(ExitCode.Failed);
        unknown.Err.ShouldContain("Quelle unbekannt: gibt-es-nicht");
        otherKind.Code.ShouldBe(ExitCode.Failed);
        otherKind.Err.ShouldContain("kompatibel");
        silent.Code.ShouldBe(ExitCode.Failed);
        silent.Err.ShouldContain("Keine Eingabe; nichts gespeichert.");
        keyboard.Asked.ShouldBeEmpty();
        (await StatusAsync(hub)).Keys.ShouldBe(0);
    }

    [Fact]
    public async Task Clear_deletes_the_stored_key_even_at_a_locked_store_and_names_the_variable_that_counts_again()
    {
        await using var hub = Service();
        var (client, _) = await OpenStoreAsync(hub);
        await client.AddSourceAsync(Compatible(keyVariable: KeyName), Cancel);
        await client.SetSourceKeyAsync("mammut", Value(), Cancel);
        await client.LockSecretsAsync(Cancel);

        var (code, output, error) = await RunAsync(CliRunner.HostFor(hub), "source", "key", "mammut", "--clear");

        code.ShouldBe(ExitCode.Ok, error);
        output.Trim().ShouldBe($"mammut  kein gespeicherter Schlüssel mehr; es gilt die Variable {KeyName}");
        (await StatusAsync(hub)).ShouldBe(new SecretStoreStatus(SecretStoreState.Locked, 0));
    }

    [Fact]
    public async Task Ls_shows_for_each_source_where_its_key_comes_from()
    {
        await using var hub = Service();
        hub.Host.Variables["GESETZT"] = Value();
        var (client, word) = await OpenStoreAsync(hub);
        await client.AddSourceAsync(Compatible("Eins", "https://eins.example"), Cancel);
        await client.AddSourceAsync(Compatible("Zwei", "https://zwei.example"), Cancel);
        await client.AddSourceAsync(Compatible("Drei", "https://drei.example", "GESETZT"), Cancel);
        await client.AddSourceAsync(Compatible("Vier", "https://vier.example", "NICHT_GESETZT"), Cancel);
        await client.AddSourceAsync(Compatible("Fuenf", "https://fuenf.example"), Cancel);
        await client.AddSourceAsync(new SourceAddParams("ollama", "Ollama", "http://127.0.0.1:11434"), Cancel);
        await client.SetSourceKeyAsync("eins", Value(), Cancel);
        await client.SetSourceKeyAsync("zwei", Value(), Cancel);
        Sql(hub.DataDir, "UPDATE source_keys SET value = zeroblob(length(value)) WHERE source_id = 'zwei'");

        var open = Column(await RunAsync(CliRunner.HostFor(hub), "source", "ls"));
        await client.LockSecretsAsync(Cancel);
        var locked = Column(await RunAsync(CliRunner.HostFor(hub), "source", "ls"));
        await client.UnlockSecretsAsync(word, Cancel);

        open["QUELLE"].ShouldBe("SCHLÜSSEL");
        open["eins"].ShouldBe("gespeichert");
        open["zwei"].ShouldBe("nicht lesbar");
        open["drei"].ShouldBe("Variable GESETZT");
        open["vier"].ShouldBe("fehlt");
        open["fuenf"].ShouldBe("-");
        open["ollama"].ShouldBe("-");
        locked["eins"].ShouldBe("Speicher zu");
        locked["zwei"].ShouldBe("Speicher zu");
        locked["drei"].ShouldBe("Variable GESETZT");
    }

    /// <summary>Die Spalte SCHLÜSSEL je Quelle: die Ausgabe ist in Spalten gesetzt, die Überschrift nennt ihre Stelle.</summary>
    private static Dictionary<string, string> Column((ExitCode Code, string Out, string Err) run)
    {
        run.Code.ShouldBe(ExitCode.Ok, run.Err);
        var lines = run.Out.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.TrimEnd('\r')).ToList();
        var from = lines[0].IndexOf("SCHLÜSSEL", StringComparison.Ordinal);
        var to = lines[0].IndexOf("ADRESSE", StringComparison.Ordinal);
        return lines.ToDictionary(
            line => line.Split(' ', 2)[0],
            line => line[from..Math.Min(to, line.Length)].Trim());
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

    /// <summary>Ein Terminal als Attrappe: hält jede Frage fest und antwortet der Reihe nach; danach bricht es ab.</summary>
    private sealed class Keyboard(params string[] answers)
    {
        private readonly Queue<string> _answers = new(answers);

        public List<string> Asked { get; } = [];

        public CliHost At(HubFixture hub) => CliRunner.HostFor(hub) with { ReadHidden = Read };

        private string? Read(string question)
        {
            Asked.Add(question);
            return _answers.Count > 0 ? _answers.Dequeue() : null;
        }
    }
}
