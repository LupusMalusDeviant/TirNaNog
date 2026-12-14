using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TirNaNog.Core;
using TirNaNog.Protocol;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für den Schlüsselspeicher am ganzen Dienst, gegen Vertrag 0009, „Methoden": über die echte Pipe und
/// den echten Client. Jeder Test hat seinen eigenen Datenordner; der wirkliche wird nie berührt. Schlüssel
/// und Passwörter sind erfunden und entstehen zur Laufzeit. Die Rundenzahl senkt kein Test, deshalb schließt
/// jeder so selten auf wie möglich.
/// </summary>
public sealed class SecretServiceTests
{
    private const string Mammut = "https://api.mammut.example";

    private const string Zweite = "https://api.zweite.example";

    /// <summary>Der Name einer Schlüsselvariable; ihren Wert setzt hier niemand.</summary>
    private const string KeyName = "MAMMUT_SCHLUESSEL";

    private static readonly string[] All = [SourceApis.Anthropic, SourceApis.OpenAiChat, SourceApis.OpenAiResponses];

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Ein erfundenes Passwort in gültiger Form.</summary>
    private static string Word() => "wort-" + Guid.NewGuid().ToString("N");

    /// <summary>Ein erfundener Schlüssel; sieht nicht aus wie der eines Anbieters.</summary>
    private static string Value() => "wert-" + Guid.NewGuid().ToString("N");

    private static HubFixture Service(string? dataDir = null)
    {
        Assert.SkipUnless(AesGcm.IsSupported, "Auf diesem System fehlt AES-GCM; dort gibt es den Speicher nicht (Vertrag 0009).");
        return new HubFixture(dataDir);
    }

    private static SourceAddParams Compatible(string name = "Mammut", string endpoint = Mammut, string? keyVariable = null) =>
        new(SourceRules.CompatibleKind, name, endpoint, null, null, null, keyVariable, All, null);

    private static async Task<RpcException> FailsAsync(Func<Task> call) => await Should.ThrowAsync<RpcException>(call);

    /// <summary>Warum der Speicher ablehnt: <c>data.kind</c> am Fehler -32019.</summary>
    private static string Kind(RpcException failure)
    {
        failure.Code.ShouldBe(ErrorCodes.SecretStore);
        return failure.Data!.Value.Deserialize(ProtocolJson.Default.SecretErrorData)!.Kind;
    }

    /// <summary>Welches Feld der Dienst ablehnt: <c>data.field</c> am Fehler -32011.</summary>
    private static string Field(RpcException failure)
    {
        failure.Code.ShouldBe(ErrorCodes.SourceInvalid);
        return failure.Data!.Value.Deserialize(ProtocolJson.Default.FieldData)!.Field;
    }

    /// <summary>Wartet auf eine Mitteilung secrets.changed mit diesem Stand.</summary>
    private static async Task<SecretStoreStatus> SecretsNoticeAsync(HubFixture hub, SecretStoreStatus expected)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(HubFixture.Limit);
        while (true)
        {
            foreach (var (method, parameters) in hub.Notifications.All)
            {
                if (method == Methods.SecretsChanged
                    && parameters?.Deserialize(ProtocolJson.Default.SecretStoreStatus) is { } status
                    && status == expected)
                {
                    return status;
                }
            }

            await Task.Delay(15, timeout.Token);
        }
    }

    private static string ReadShared(string file)
    {
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return Encoding.UTF8.GetString(bytes) + "\n" + Encoding.Unicode.GetString(bytes);
    }

    /// <summary>Die Dateien unter diesem Ordner, in denen der Wert steht; geprüft wird in UTF-8 und UTF-16.</summary>
    private static List<string> FilesHolding(string folder, string value) =>
        [.. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Where(file => ReadShared(file).Contains(value, StringComparison.Ordinal))];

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
    public async Task A_fresh_service_has_no_store_and_no_source_a_stored_key()
    {
        await using var hub = Service();
        var client = await hub.ConnectAsync();

        var named = await client.AddSourceAsync(Compatible(keyVariable: KeyName), Cancel);
        var bare = await client.AddSourceAsync(Compatible("Zweite", Zweite), Cancel);
        var ollama = await client.AddSourceAsync(new SourceAddParams("ollama", "Ollama", "http://127.0.0.1:11434"), Cancel);

        (await client.SecretsStatusAsync(Cancel)).ShouldBe(new SecretStoreStatus(SecretStoreState.None, 0));
        named.Key.ShouldBe(SourceKeyOrigin.Variable);
        bare.Key.ShouldBe(SourceKeyOrigin.None);
        ollama.Key.ShouldBe(SourceKeyOrigin.None);
        foreach (var source in new[] { named, bare, ollama })
        {
            source.KeySetAt.ShouldBeNull();
        }

        bare.KeyProblem.ShouldBeNull();
        ollama.KeyProblem.ShouldBeNull();

        // N16: eine genannte Variable, die der Dienst nicht sieht, sagt die Quelle selbst.
        named.KeyProblem.ShouldBe(SecretRules.VariableMissing(KeyName));
        hub.Host.Variables[KeyName] = Value();
        (await client.ListSourcesAsync(Cancel)).Single(s => s.Id == named.Id).KeyProblem.ShouldBeNull();
    }

    [Fact]
    public async Task Without_a_store_a_key_and_the_unlocking_are_refused_with_what_to_do_first()
    {
        await using var hub = Service();
        var client = await hub.ConnectAsync();
        var source = await client.AddSourceAsync(Compatible(), Cancel);

        var key = await FailsAsync(() => client.SetSourceKeyAsync(source.Id, Value(), Cancel));
        var unlock = await FailsAsync(() => client.UnlockSecretsAsync(Word(), Cancel));

        Kind(key).ShouldBe(SecretErrorKinds.None);
        key.Message.ShouldContain("Setze zuerst ein Passwort");
        Kind(unlock).ShouldBe(SecretErrorKinds.None);
        (await client.SecretsStatusAsync(Cancel)).State.ShouldBe(SecretStoreState.None);
    }

    [Fact]
    public async Task A_password_creates_the_store_leaves_it_open_and_tells_the_clients()
    {
        await using var hub = Service();
        var client = await hub.ConnectAsync();

        var status = await client.SetSecretsPasswordAsync(Word(), null, Cancel);

        var open = new SecretStoreStatus(SecretStoreState.Open, 0);
        status.ShouldBe(open);
        (await client.SecretsStatusAsync(Cancel)).ShouldBe(open);
        await SecretsNoticeAsync(hub, open);
    }

    [Fact]
    public async Task A_stored_key_shows_at_the_source_and_goes_before_the_variable()
    {
        await using var hub = Service();
        var client = await hub.ConnectAsync();
        var source = await client.AddSourceAsync(Compatible(keyVariable: KeyName), Cancel);
        await client.SetSecretsPasswordAsync(Word(), null, Cancel);

        var stored = await client.SetSourceKeyAsync(source.Id, Value(), Cancel);

        stored.Id.ShouldBe(source.Id);
        stored.Key.ShouldBe(SourceKeyOrigin.Store);
        stored.KeySetAt.ShouldBe(hub.Time.GetUtcNow());
        stored.KeyProblem.ShouldBeNull();
        stored.KeyVariable.ShouldBe(KeyName);
        (await client.SecretsStatusAsync(Cancel)).ShouldBe(new SecretStoreStatus(SecretStoreState.Open, 1));
        (await client.ListSourcesAsync(Cancel)).Single(s => s.Id == source.Id).Key.ShouldBe(SourceKeyOrigin.Store);
        await hub.Notifications.WaitForSourceAsync(s => s.Id == source.Id && s.Key == SourceKeyOrigin.Store);
        await SecretsNoticeAsync(hub, new SecretStoreStatus(SecretStoreState.Open, 1));
    }

    [Fact]
    public async Task Clearing_the_key_falls_back_to_the_variable_and_a_second_time_changes_nothing()
    {
        await using var hub = Service();
        var client = await hub.ConnectAsync();
        var source = await client.AddSourceAsync(Compatible(keyVariable: KeyName), Cancel);
        await client.SetSecretsPasswordAsync(Word(), null, Cancel);
        await client.SetSourceKeyAsync(source.Id, Value(), Cancel);

        var cleared = await client.ClearSourceKeyAsync(source.Id, Cancel);
        var again = await client.ClearSourceKeyAsync(source.Id, Cancel);

        cleared.Key.ShouldBe(SourceKeyOrigin.Variable);
        cleared.KeySetAt.ShouldBeNull();
        again.Key.ShouldBe(SourceKeyOrigin.Variable);
        (await client.SecretsStatusAsync(Cancel)).ShouldBe(new SecretStoreStatus(SecretStoreState.Open, 0));
        await SecretsNoticeAsync(hub, new SecretStoreStatus(SecretStoreState.Open, 0));
    }

    [Fact]
    public async Task Locking_marks_the_sources_with_a_stored_key_and_only_those()
    {
        await using var hub = Service();
        var client = await hub.ConnectAsync();
        var keyed = await client.AddSourceAsync(Compatible(), Cancel);
        var bare = await client.AddSourceAsync(Compatible("Zweite", Zweite), Cancel);
        await client.SetSecretsPasswordAsync(Word(), null, Cancel);
        await client.SetSourceKeyAsync(keyed.Id, Value(), Cancel);

        var status = await client.LockSecretsAsync(Cancel);

        status.ShouldBe(new SecretStoreStatus(SecretStoreState.Locked, 1));
        var sources = await client.ListSourcesAsync(Cancel);
        var marked = sources.Single(s => s.Id == keyed.Id);
        marked.Key.ShouldBe(SourceKeyOrigin.Store);
        marked.KeyProblem.ShouldBe(SecretRules.LockedProblem);
        sources.Single(s => s.Id == bare.Id).KeyProblem.ShouldBeNull();
        await hub.Notifications.WaitForSourceAsync(s => s.Id == keyed.Id && s.KeyProblem == SecretRules.LockedProblem);
        await SecretsNoticeAsync(hub, status);
        hub.Notifications.All
            .Where(n => n.Method == Methods.SourceChanged)
            .Select(n => n.Params!.Value.Deserialize(ProtocolJson.Default.ModelSource)!)
            .ShouldNotContain(s => s.Id == bare.Id && s.KeyProblem != null);
    }

    [Fact]
    public async Task A_locked_store_takes_no_key_but_lets_one_be_cleared()
    {
        await using var hub = Service();
        var client = await hub.ConnectAsync();
        var source = await client.AddSourceAsync(Compatible(), Cancel);
        await client.SetSecretsPasswordAsync(Word(), null, Cancel);
        await client.SetSourceKeyAsync(source.Id, Value(), Cancel);
        await client.LockSecretsAsync(Cancel);

        var refused = await FailsAsync(() => client.SetSourceKeyAsync(source.Id, Value(), Cancel));
        var cleared = await client.ClearSourceKeyAsync(source.Id, Cancel);

        Kind(refused).ShouldBe(SecretErrorKinds.Locked);
        refused.Message.ShouldContain("Schließe ihn zuerst");
        cleared.Key.ShouldBe(SourceKeyOrigin.None);
        cleared.KeyProblem.ShouldBeNull();
        (await client.SecretsStatusAsync(Cancel)).ShouldBe(new SecretStoreStatus(SecretStoreState.Locked, 0));
    }

    [Fact]
    public async Task Removing_a_source_deletes_its_key_even_when_the_store_is_locked()
    {
        await using var hub = Service();
        var client = await hub.ConnectAsync();
        var source = await client.AddSourceAsync(Compatible(), Cancel);
        await client.SetSecretsPasswordAsync(Word(), null, Cancel);
        await client.SetSourceKeyAsync(source.Id, Value(), Cancel);
        await client.LockSecretsAsync(Cancel);

        await client.RemoveSourceAsync(source.Id, Cancel);
        var again = await client.AddSourceAsync(Compatible(), Cancel);

        again.Id.ShouldBe(source.Id);
        again.Key.ShouldBe(SourceKeyOrigin.None);
        again.KeyProblem.ShouldBeNull();
        (await client.SecretsStatusAsync(Cancel)).ShouldBe(new SecretStoreStatus(SecretStoreState.Locked, 0));
        await SecretsNoticeAsync(hub, new SecretStoreStatus(SecretStoreState.Locked, 0));
    }

    [Fact]
    public async Task After_a_restart_the_store_is_locked_until_the_password_opens_it()
    {
        var dataDir = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        try
        {
            var word = Word();
            string id;
            DateTimeOffset setAt;
            await using (var first = Service(dataDir))
            {
                var client = await first.ConnectAsync();
                id = (await client.AddSourceAsync(Compatible(), Cancel)).Id;
                await client.SetSecretsPasswordAsync(word, null, Cancel);
                setAt = (await client.SetSourceKeyAsync(id, Value(), Cancel)).KeySetAt!.Value;
            }

            await using var second = Service(dataDir);
            var again = await second.ConnectAsync();

            (await again.SecretsStatusAsync(Cancel)).ShouldBe(new SecretStoreStatus(SecretStoreState.Locked, 1));
            var locked = (await again.ListSourcesAsync(Cancel)).Single(s => s.Id == id);
            locked.Key.ShouldBe(SourceKeyOrigin.Store);
            locked.KeyProblem.ShouldBe(SecretRules.LockedProblem);

            (await again.UnlockSecretsAsync(word, Cancel)).ShouldBe(new SecretStoreStatus(SecretStoreState.Open, 1));

            var open = (await again.ListSourcesAsync(Cancel)).Single(s => s.Id == id);
            open.KeyProblem.ShouldBeNull();
            open.KeySetAt.ShouldBe(setAt);
            await second.Notifications.WaitForSourceAsync(s => s.Id == id && s.Key == SourceKeyOrigin.Store && s.KeyProblem == null);
        }
        finally
        {
            Drop(dataDir);
        }
    }

    [Fact]
    public async Task A_wrong_password_is_refused_without_a_hint_and_five_of_them_cost_a_wait()
    {
        await using var hub = Service();
        var client = await hub.ConnectAsync();
        var word = Word();
        await client.SetSecretsPasswordAsync(word, null, Cancel);
        await client.LockSecretsAsync(Cancel);

        for (var attempt = 0; attempt < SecretRules.FreeAttempts; attempt++)
        {
            var wrong = await FailsAsync(() => client.UnlockSecretsAsync(Word(), Cancel));
            Kind(wrong).ShouldBe(SecretErrorKinds.WrongPassword);
            wrong.Message.ShouldBe("Das Passwort stimmt nicht.");
        }

        var early = await FailsAsync(() => client.UnlockSecretsAsync(word, Cancel));
        Kind(early).ShouldBe(SecretErrorKinds.Wait);
        early.Message.ShouldContain("in 1 Sekunde.");
        (await client.SecretsStatusAsync(Cancel)).State.ShouldBe(SecretStoreState.Locked);

        hub.Time.Advance(TimeSpan.FromSeconds(1));
        (await client.UnlockSecretsAsync(word, Cancel)).State.ShouldBe(SecretStoreState.Open);
    }

    [Fact]
    public async Task Changing_the_password_needs_the_current_one_and_keeps_the_keys()
    {
        await using var hub = Service();
        var client = await hub.ConnectAsync();
        var source = await client.AddSourceAsync(Compatible(), Cancel);
        var old = Word();
        var next = Word();
        await client.SetSecretsPasswordAsync(old, null, Cancel);
        await client.SetSourceKeyAsync(source.Id, Value(), Cancel);

        var missing = await FailsAsync(() => client.SetSecretsPasswordAsync(next, null, Cancel));
        var wrong = await FailsAsync(() => client.SetSecretsPasswordAsync(next, Word(), Cancel));
        var changed = await client.SetSecretsPasswordAsync(next, old, Cancel);
        await client.LockSecretsAsync(Cancel);
        var stale = await FailsAsync(() => client.UnlockSecretsAsync(old, Cancel));
        var opened = await client.UnlockSecretsAsync(next, Cancel);

        Kind(missing).ShouldBe(SecretErrorKinds.CurrentRequired);
        Kind(wrong).ShouldBe(SecretErrorKinds.WrongPassword);
        changed.ShouldBe(new SecretStoreStatus(SecretStoreState.Open, 1));
        Kind(stale).ShouldBe(SecretErrorKinds.WrongPassword);
        opened.ShouldBe(new SecretStoreStatus(SecretStoreState.Open, 1));
        var kept = (await client.ListSourcesAsync(Cancel)).Single(s => s.Id == source.Id);
        kept.Key.ShouldBe(SourceKeyOrigin.Store);
        kept.KeyProblem.ShouldBeNull();
    }

    [Fact]
    public async Task A_password_in_the_wrong_form_is_refused_and_never_repeated()
    {
        await using var hub = Service();
        var client = await hub.ConnectAsync();
        var marker = Guid.NewGuid().ToString("N")[..8];
        var withControl = Word() + "\u0007" + marker;

        var tooShort = await FailsAsync(() => client.SetSecretsPasswordAsync(marker, null, Cancel));
        var control = await FailsAsync(() => client.SetSecretsPasswordAsync(withControl, null, Cancel));
        var absent = await FailsAsync(() => client.CallAsync(
            Methods.SecretsSetPassword, JsonSerializer.SerializeToElement(new Dictionary<string, int> { ["password"] = 4711 }), Cancel));

        Kind(tooShort).ShouldBe(SecretErrorKinds.InvalidPassword);
        Kind(control).ShouldBe(SecretErrorKinds.InvalidPassword);
        absent.Code.ShouldBe(ErrorCodes.InvalidParams);
        foreach (var failure in new[] { tooShort, control, absent })
        {
            failure.Message.ShouldNotContain(marker);
            failure.Message.ShouldNotContain("4711");
        }

        (await client.SecretsStatusAsync(Cancel)).State.ShouldBe(SecretStoreState.None);
    }

    [Fact]
    public async Task A_key_in_the_wrong_form_is_refused_with_its_field_and_never_repeated()
    {
        await using var hub = Service();
        var client = await hub.ConnectAsync();
        var source = await client.AddSourceAsync(Compatible(), Cancel);
        await client.SetSecretsPasswordAsync(Word(), null, Cancel);
        var left = Value();
        var right = Value();
        string[] wrong = [string.Empty, "   ", new string('k', SecretRules.MaxKeyLength + 1), left + "\u0007" + right];

        foreach (var key in wrong)
        {
            var failure = await FailsAsync(() => client.SetSourceKeyAsync(source.Id, key, Cancel));

            Field(failure).ShouldBe("key");
            failure.Message.ShouldNotContain(left);
            failure.Message.ShouldNotContain(right);
            failure.Message.ShouldNotContain(new string('k', 20));
        }

        (await client.SecretsStatusAsync(Cancel)).Keys.ShouldBe(0);
        (await client.ListSourcesAsync(Cancel)).Single().Key.ShouldBe(SourceKeyOrigin.None);
    }

    [Fact]
    public async Task Only_a_compatible_source_takes_a_key()
    {
        await using var hub = Service();
        var client = await hub.ConnectAsync();
        var ollama = await client.AddSourceAsync(new SourceAddParams("ollama", "Ollama", "http://127.0.0.1:11434"), Cancel);
        await client.SetSecretsPasswordAsync(Word(), null, Cancel);

        var set = await FailsAsync(() => client.SetSourceKeyAsync(ollama.Id, Value(), Cancel));
        var clear = await FailsAsync(() => client.ClearSourceKeyAsync(ollama.Id, Cancel));
        var unknown = await FailsAsync(() => client.SetSourceKeyAsync("gibt-es-nicht", Value(), Cancel));

        Field(set).ShouldBe("sourceId");
        Field(clear).ShouldBe("sourceId");
        unknown.Code.ShouldBe(ErrorCodes.SourceInvalid);
        (await client.SecretsStatusAsync(Cancel)).Keys.ShouldBe(0);
    }

    [Theory]
    [InlineData(Vault)]
    [InlineData(Keys)]
    public async Task A_source_that_takes_no_key_is_refused_as_such_even_when_the_store_is_damaged(string table)
    {
        // Was an der Anfrage falsch ist, sagt der Dienst, bevor er den Speicher fragt: sonst hieße es
        // „innerer Fehler", und der Aufrufer wüsste nicht, dass seine Quelle gar keinen Schlüssel nimmt.
        var folder = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        try
        {
            await using var hub = Service(folder);
            var client = await hub.ConnectAsync();
            var ollama = await client.AddSourceAsync(new SourceAddParams("ollama", "Ollama", "http://127.0.0.1:11434"), Cancel);
            Damage(folder, table);

            var set = await FailsAsync(() => client.SetSourceKeyAsync(ollama.Id, Value(), Cancel));
            var clear = await FailsAsync(() => client.ClearSourceKeyAsync(ollama.Id, Cancel));
            var unknownSet = await FailsAsync(() => client.SetSourceKeyAsync("gibt-es-nicht", Value(), Cancel));
            var unknownClear = await FailsAsync(() => client.ClearSourceKeyAsync("gibt-es-nicht", Cancel));

            Field(set).ShouldBe("sourceId");
            Field(clear).ShouldBe("sourceId");
            unknownSet.Code.ShouldBe(ErrorCodes.SourceInvalid);
            unknownClear.Code.ShouldBe(ErrorCodes.SourceInvalid);
        }
        finally
        {
            Drop(folder);
        }
    }

    /// <summary>
    /// Beschädigt ist einmal die Tabelle des Speichers, einmal die der Schlüssel: die Form des Schlüssels
    /// prüft der Dienst, bevor er eine von beiden liest – auch nicht für den Stand der Quelle.
    /// </summary>
    [Theory]
    [InlineData(Vault)]
    [InlineData(Keys)]
    public async Task A_key_in_the_wrong_form_is_refused_as_such_even_when_the_store_is_damaged(string table)
    {
        var folder = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        try
        {
            await using var hub = Service(folder);
            var client = await hub.ConnectAsync();
            var source = await client.AddSourceAsync(Compatible(), Cancel);
            Damage(folder, table);

            var failure = await FailsAsync(() => client.SetSourceKeyAsync(source.Id, "   ", Cancel));

            Field(failure).ShouldBe("key");
        }
        finally
        {
            Drop(folder);
        }
    }

    [Fact]
    public async Task A_damaged_store_is_an_inner_error_for_a_source_that_takes_a_key_and_costs_no_key()
    {
        var folder = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        try
        {
            await using var hub = Service(folder);
            var client = await hub.ConnectAsync();
            var source = await client.AddSourceAsync(Compatible(), Cancel);
            await client.SetSecretsPasswordAsync(Word(), null, Cancel);
            await client.SetSourceKeyAsync(source.Id, Value(), Cancel);
            var stored = StoredKeys(folder);
            Damage(folder);

            var set = await FailsAsync(() => client.SetSourceKeyAsync(source.Id, Value(), Cancel));
            var clear = await FailsAsync(() => client.ClearSourceKeyAsync(source.Id, Cancel));

            set.Code.ShouldBe(ErrorCodes.InternalError);
            clear.Code.ShouldBe(ErrorCodes.InternalError);

            // Der Fehler kam, bevor etwas geschah: der gespeicherte Schlüssel ist weder ersetzt noch gelöscht.
            stored.ShouldNotBeEmpty();
            StoredKeys(folder).ShouldBe(stored);
        }
        finally
        {
            Drop(folder);
        }
    }

    /// <summary>Die Tabelle des Speichers selbst: ohne sie scheitert jede Frage nach seinem Stand.</summary>
    private const string Vault = "secret_vault";

    /// <summary>Die Tabelle der Schlüssel: ohne sie scheitert die Frage, ob eine Quelle einen gespeicherten hat.</summary>
    private const string Keys = "source_keys";

    /// <summary>Nimmt dem Speicher eine seiner Tabellen weg, während der Dienst läuft.</summary>
    private static void Damage(string folder, string table = Vault) =>
        Sql(folder, table == Keys ? "DROP TABLE source_keys" : "DROP TABLE secret_vault");

    /// <summary>Was unter den Quellen gespeichert ist, verschlüsselt wie in der Ablage; ändert sich mit jedem Speichern.</summary>
    private static string StoredKeys(string folder) =>
        Sql(folder, "SELECT COALESCE(group_concat(source_id || ':' || hex(value), ' '), '') FROM source_keys");

    private static string Sql(string folder, string sql)
    {
        using var connection = new Microsoft.Data.Sqlite.SqliteConnection(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(folder, "tirnanog.db"),
            Pooling = false,
        }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar() as string ?? string.Empty;
    }

    [Fact]
    public async Task Emptying_needs_the_confirmation_and_then_takes_keys_and_password()
    {
        await using var hub = Service();
        hub.Host.Variables[KeyName] = Value();
        var client = await hub.ConnectAsync();
        var source = await client.AddSourceAsync(Compatible(keyVariable: KeyName), Cancel);
        var word = Word();
        await client.SetSecretsPasswordAsync(word, null, Cancel);
        await client.SetSourceKeyAsync(source.Id, Value(), Cancel);
        await client.LockSecretsAsync(Cancel);

        var unconfirmed = await FailsAsync(() => client.CallAsync(
            Methods.SecretsReset, JsonSerializer.SerializeToElement(new Dictionary<string, bool> { ["confirm"] = false }), Cancel));
        var bare = await FailsAsync(() => client.CallAsync(Methods.SecretsReset, null, Cancel));
        var before = await client.SecretsStatusAsync(Cancel);
        var emptied = await client.ResetSecretsAsync(Cancel);

        Kind(unconfirmed).ShouldBe(SecretErrorKinds.Unconfirmed);
        Kind(bare).ShouldBe(SecretErrorKinds.Unconfirmed);
        before.ShouldBe(new SecretStoreStatus(SecretStoreState.Locked, 1));
        emptied.ShouldBe(new SecretStoreStatus(SecretStoreState.None, 0));
        var back = (await client.ListSourcesAsync(Cancel)).Single();
        back.Key.ShouldBe(SourceKeyOrigin.Variable);
        back.KeySetAt.ShouldBeNull();
        back.KeyProblem.ShouldBeNull();
        await hub.Notifications.WaitForSourceAsync(s => s.Id == source.Id && s.Key == SourceKeyOrigin.Variable && s.KeyProblem == null);
        await SecretsNoticeAsync(hub, emptied);
        Kind(await FailsAsync(() => client.UnlockSecretsAsync(word, Cancel))).ShouldBe(SecretErrorKinds.None);
    }

    [Fact]
    public async Task Key_and_password_stand_in_no_answer_notification_log_or_file()
    {
        await using var hub = Service();
        var talk = new Talk(await hub.ConnectAsync());
        var word = Word();
        var next = Word();
        var guess = Word();
        var first = Value();
        var second = Value();
        var broken = Value();

        var id = (await talk.CallAsync(
            Methods.SourceAdd,
            ("kind", SourceRules.CompatibleKind), ("name", "Mammut"), ("endpoint", Mammut), ("apis", All))).GetProperty("id").GetString()!;
        await talk.FailsAsync(Methods.SourceSetKey, ("sourceId", id), ("key", first));
        await talk.CallAsync(Methods.SecretsSetPassword, ("password", word));
        var stored = await talk.CallAsync(Methods.SourceSetKey, ("sourceId", id), ("key", "  " + first + "  "));
        await talk.FailsAsync(Methods.SourceSetKey, ("sourceId", id), ("key", broken + "\u0007" + broken));
        await talk.CallAsync(Methods.SourceList);
        await talk.CallAsync(Methods.SecretsStatus);
        await talk.CallAsync(Methods.SecretsLock);
        await talk.FailsAsync(Methods.SourceSetKey, ("sourceId", id), ("key", second));
        await talk.FailsAsync(Methods.SecretsUnlock, ("password", guess));
        await talk.CallAsync(Methods.SecretsUnlock, ("password", word));
        await talk.FailsAsync(Methods.SecretsSetPassword, ("password", next), ("current", guess));
        await talk.CallAsync(Methods.SecretsSetPassword, ("password", next), ("current", word));
        await talk.CallAsync(Methods.SourceSetKey, ("sourceId", id), ("key", second));
        await talk.CallAsync(Methods.SourceClearKey, ("sourceId", id));
        await talk.CallAsync(Methods.SourceSetKey, ("sourceId", id), ("key", first));
        var log = ReadShared(Path.Combine(hub.DataDir, "logs", "dienst.log"));
        var held = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var secret in new[] { word, next, guess, first, second, broken })
        {
            // Solange der Speicher gefüllt und offen ist: so stehen die Werte in der Ablage, wie sie dort liegen.
            held[secret] = FilesHolding(hub.DataDir, secret);
        }

        await talk.CallAsync(Methods.SecretsReset, ("confirm", true));

        // Mitteilungen kommen in ihrer Reihenfolge an: ist diese da, sind es alle davor.
        await talk.CallAsync(Methods.SourceAdd, ("kind", SourceRules.CompatibleKind), ("name", "Marke"), ("endpoint", Zweite), ("apis", All));
        await hub.Notifications.WaitForSourceAsync(s => s.Name == "Marke");
        var notices = hub.Notifications.All.Select(n => n.Method + " " + n.Params?.GetRawText()).ToList();

        stored.GetProperty("key").GetString().ShouldBe("store");
        notices.Count(n => n.StartsWith(Methods.SecretsChanged, StringComparison.Ordinal)).ShouldBeGreaterThanOrEqualTo(6);
        log.ShouldContain($"Schlüssel der Quelle {id} gespeichert.");
        log.ShouldContain("Schlüsselspeicher aufgeschlossen.");
        log.ShouldContain("Passwort des Schlüsselspeichers gesetzt.");

        // Die Gegenprobe: was wirklich dasteht, findet dieselbe Suche an allen vier Orten.
        talk.Seen.ShouldContain(text => text.Contains(id, StringComparison.Ordinal));
        notices.ShouldContain(text => text.Contains(id, StringComparison.Ordinal));
        FilesHolding(hub.DataDir, id).Select(Path.GetFileName).ShouldBe(["dienst.log", "tirnanog.db"], ignoreOrder: true);
        foreach (var secret in new[] { word, next, guess, first, second, broken })
        {
            talk.Seen.ShouldAllBe(text => !text.Contains(secret, StringComparison.Ordinal));
            notices.ShouldAllBe(text => !text.Contains(secret, StringComparison.Ordinal));
            log.ShouldNotContain(secret);
            held[secret].ShouldBeEmpty();
            FilesHolding(hub.DataDir, secret).ShouldBeEmpty();
        }
    }

    /// <summary>Spricht roh mit dem Dienst und hält jede Antwort und jeden Fehler als Text fest.</summary>
    private sealed class Talk(HubClient client)
    {
        public List<string> Seen { get; } = [];

        public async Task<JsonElement> CallAsync(string method, params (string Name, object Value)[] parameters)
        {
            var answer = await client.CallAsync(method, Parameters(parameters), Cancel);
            Seen.Add(answer.GetRawText());
            return answer;
        }

        public async Task<RpcException> FailsAsync(string method, params (string Name, object Value)[] parameters)
        {
            var failure = await Should.ThrowAsync<RpcException>(() => client.CallAsync(method, Parameters(parameters), Cancel));
            Seen.Add(failure.Message + " " + failure.Data?.GetRawText());
            return failure;
        }

        private static JsonElement Parameters((string Name, object Value)[] parameters) =>
            JsonSerializer.SerializeToElement(parameters.ToDictionary(p => p.Name, p => p.Value));
    }
}
