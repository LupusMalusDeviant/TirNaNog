using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using TirNaNog.Adapters;
using TirNaNog.Core;
using TirNaNog.Dienst;
using TirNaNog.Protocol;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests dafür, dass der gespeicherte Schlüssel einer Quelle nie ohne sie zurückbleibt und nie an eine andere
/// geht, gegen Vertrag 0009, Regel 9 und den Nachtrag N29 (Befund 8 des ersten Reviews). Jeder Test hat seinen
/// eigenen Datenordner; der wirkliche wird nie berührt. Schlüssel und Passwörter sind erfunden und entstehen
/// zur Laufzeit. Ein Test prüft genau ein Verhalten, und sein Name sagt, welches.
/// </summary>
public sealed class SourceRemovalTests
{
    private const string Mammut = "https://api.mammut.example";

    private const string Zweite = "https://api.zweite.example";

    private static readonly string[] All = [SourceApis.Anthropic, SourceApis.OpenAiChat, SourceApis.OpenAiResponses];

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Ein erfundenes Passwort in gültiger Form.</summary>
    private static string Word() => "wort-" + Guid.NewGuid().ToString("N");

    /// <summary>Ein erfundener Schlüssel; sieht nicht aus wie der eines Anbieters.</summary>
    private static string Value() => "wert-" + Guid.NewGuid().ToString("N");

    private static string Folder()
    {
        Assert.SkipUnless(AesGcm.IsSupported, "Auf diesem System fehlt AES-GCM; dort gibt es den Speicher nicht (Vertrag 0009).");
        return Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
    }

    private static SourceAddParams Compatible(string endpoint = Mammut) =>
        new(SourceRules.CompatibleKind, "Mammut", endpoint, null, null, null, null, All, null);

    private static void Sql(string folder, string sql, params (string Name, object Value)[] parameters)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(folder, "tirnanog.db"),
            Pooling = false,
        }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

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

    /// <summary>Ein Dienst legt eine Quelle mit gespeichertem Schlüssel an und endet; zurück kommt ihre Kennung.</summary>
    private static async Task<string> SourceWithKeyAsync(string folder, string word)
    {
        await using var hub = new HubFixture(folder);
        var client = await hub.ConnectAsync();
        var id = (await client.AddSourceAsync(Compatible(), Cancel)).Id;
        await client.SetSecretsPasswordAsync(word, null, Cancel);
        await client.SetSourceKeyAsync(id, Value(), Cancel);
        return id;
    }

    /// <summary>Die Verwaltung der Quellen ohne Dienst darum, auf demselben Datenordner.</summary>
    private static SourceManager Manager(string folder, SqliteSourceStore store)
    {
        var time = new ManualTime();
        return new SourceManager(
            store,
            new SourceServices(new FakeSourceProbe(), new FakeSourceProcesses(time), Host: null),
            new HubOptions(folder, HubFixture.NewPipeName()),
            time,
            new HubLog(folder));
    }

    [Theory]
    [InlineData("DELETE FROM sources WHERE id = $id")]
    [InlineData("UPDATE sources SET json = '{' WHERE id = $id")]
    public async Task A_key_without_its_source_never_goes_to_a_new_source_of_the_same_id(string leftBehind)
    {
        // Der Stand nach einem Abbruch zwischen dem Löschen der Quelle und dem ihres Schlüssels – oder, zweite
        // Zeile, eine Quelle, deren Zeile der Dienst beim Start nicht mehr lesen kann: der Schlüssel liegt
        // unter einer Kennung, die der Dienst für frei hält.
        var folder = Folder();
        try
        {
            var word = Word();
            var id = await SourceWithKeyAsync(folder, word);
            Sql(folder, leftBehind, ("$id", id));

            await using var hub = new HubFixture(folder);
            var client = await hub.ConnectAsync();
            var other = await client.AddSourceAsync(Compatible(Zweite), Cancel);
            await client.UnlockSecretsAsync(word, Cancel);

            other.Id.ShouldBe(id);
            var listed = (await client.ListSourcesAsync(Cancel)).Single(s => s.Id == id);
            listed.Key.ShouldBe(SourceKeyOrigin.None);
            listed.Endpoint.ShouldBe(Zweite);
            (await client.SecretsStatusAsync(Cancel)).ShouldBe(new SecretStoreStatus(SecretStoreState.Open, 0));
        }
        finally
        {
            Drop(folder);
        }
    }

    [Fact]
    public async Task A_key_under_the_id_of_a_source_that_takes_none_is_neither_shown_nor_handed_to_a_session()
    {
        // Die Quelle für Ollama legt der Dienst beim Start selbst an, bevor der Speicher angeschlossen ist:
        // sie räumt nicht auf. Liegt unter ihrer Kennung ein zurückgebliebener Schlüssel, ist er für sie
        // nicht da – einen gespeicherten Schlüssel hat nur eine Quelle der Art „kompatibel“.
        var folder = Folder();
        try
        {
            var word = Word();
            var value = Value();
            await using (var first = new HubFixture(folder))
            {
                var before = await first.ConnectAsync();
                var named = await before.AddSourceAsync(
                    new SourceAddParams(SourceRules.CompatibleKind, "Ollama", Mammut, null, null, null, null, All, null), Cancel);
                named.Id.ShouldBe(OllamaSource.KindId);
                await before.SetSecretsPasswordAsync(word, null, Cancel);
                await before.SetSourceKeyAsync(named.Id, value, Cancel);
            }

            Sql(folder, "DELETE FROM sources WHERE id = $id", ("$id", OllamaSource.KindId));
            var machine = new FakeHost().Install("claude", "2.1.345 (Claude Code)").Install("ollama", "ollama version is 0.12.3");
            await using var hub = new HubFixture(folder, machine);
            hub.Probe.Ollama(OllamaSource.DefaultEndpoint);
            var client = await hub.ConnectAsync();
            await client.UnlockSecretsAsync(word, Cancel);

            var detected = (await client.ListSourcesAsync(Cancel)).Single(s => s.Id == OllamaSource.KindId);
            detected.Kind.ShouldBe(OllamaSource.KindId);
            detected.Key.ShouldBe(SourceKeyOrigin.None);
            detected.KeyProblem.ShouldBeNull();

            var profile = await client.CreateProfileAsync(
                new ProfileCreateParams("Claude über Ollama", "claude", detected.Id, "qwen3-coder:30b"), Cancel);
            profile.Startable.ShouldBeTrue(profile.Reason);
            await client.CreateSessionAsync(new SessionCreateParams(profile.Id, hub.DataDir, 80, 24), Cancel);
            var start = hub.Ptys.Last.Start;
            start.Environment.Values.ShouldAllBe(v => v == null || !v.Contains(value, StringComparison.Ordinal));
            start.Environment[SecretRules.SourceKeyVariable].ShouldBeNull();
            start.Arguments.ShouldAllBe(a => !a.Contains(value, StringComparison.Ordinal));
        }
        finally
        {
            Drop(folder);
        }
    }

    [Fact]
    public void A_removal_that_cannot_delete_the_key_leaves_the_source_where_it_was()
    {
        // Scheitert das Löschen des Schlüssels, darf die Quelle nicht schon weg sein: sonst bliebe genau der
        // Schlüssel ohne Quelle zurück.
        var folder = Folder();
        try
        {
            using var store = new SqliteSourceStore(folder);
            using var sources = Manager(folder, store);
            var id = sources.Add(Compatible()).Id;
            sources.ForgetKey = _ => throw new IOException("Die Ablage ist gesperrt.");

            Should.Throw<IOException>(() => sources.Remove(id));

            sources.List().Select(s => s.Id).ShouldBe([id]);
            store.LoadSources().Select(s => s.Id).ShouldBe([id]);
        }
        finally
        {
            Drop(folder);
        }
    }

    [Fact]
    public void A_source_does_not_come_into_being_while_a_key_under_its_id_cannot_be_deleted()
    {
        // Sonst hätte die neue Quelle den Schlüssel einer anderen.
        var folder = Folder();
        try
        {
            using var store = new SqliteSourceStore(folder);
            using var sources = Manager(folder, store);
            sources.ForgetKey = _ => throw new IOException("Die Ablage ist gesperrt.");

            Should.Throw<IOException>(() => sources.Add(Compatible()));

            sources.List().ShouldBeEmpty();
            store.LoadSources().ShouldBeEmpty();
        }
        finally
        {
            Drop(folder);
        }
    }

    [Fact]
    public void The_key_goes_before_the_source()
    {
        // Bricht der Dienst zwischen beiden Schritten ab, bleibt eine Quelle ohne Schlüssel – das sieht der
        // Nutzer und trägt ihn neu ein. Andersherum bliebe ein Schlüssel, den niemand mehr sieht.
        var folder = Folder();
        try
        {
            using var store = new SqliteSourceStore(folder);
            using var sources = Manager(folder, store);
            var id = sources.Add(Compatible()).Id;
            IReadOnlyList<string>? stillStored = null;
            sources.ForgetKey = _ => stillStored = [.. store.LoadSources().Select(s => s.Id)];

            sources.Remove(id);

            stillStored.ShouldBe([id]);
            store.LoadSources().ShouldBeEmpty();
            sources.List().ShouldBeEmpty();
        }
        finally
        {
            Drop(folder);
        }
    }

    [Fact]
    public void A_new_source_is_there_for_nobody_until_the_key_under_its_id_is_gone()
    {
        // Sonst fände ein Start, der gerade jetzt läuft, die neue Adresse und unter ihrer Kennung noch den
        // alten Schlüssel.
        var folder = Folder();
        try
        {
            using var store = new SqliteSourceStore(folder);
            using var sources = Manager(folder, store);
            IReadOnlyList<string>? visible = null;
            sources.ForgetKey = _ => visible = [.. sources.List().Select(s => s.Id)];

            var id = sources.Add(Compatible()).Id;

            visible.ShouldNotBeNull();
            visible.ShouldBeEmpty();
            sources.List().Select(s => s.Id).ShouldBe([id]);
        }
        finally
        {
            Drop(folder);
        }
    }

    [Fact]
    public async Task A_source_added_while_one_of_the_same_id_is_being_removed_stays_in_the_store()
    {
        // Das Entfernen gibt die Kennung erst frei, wenn es ganz fertig ist. Sonst löschte es am Ende die Zeile
        // der neuen Quelle: nach dem nächsten Start fehlte sie, und ihr Schlüssel bliebe zurück.
        var folder = Folder();
        try
        {
            using var store = new SqliteSourceStore(folder);
            using var sources = Manager(folder, store);
            using var added = new ManualResetEventSlim();
            var id = sources.Add(Compatible()).Id;
            Task<ModelSource>? second = null;
            sources.ForgetKey = _ =>
            {
                if (second is not null)
                {
                    return;
                }

                second = Task.Run(
                    () =>
                    {
                        try
                        {
                            return sources.Add(Compatible(Zweite));
                        }
                        finally
                        {
                            added.Set();
                        }
                    },
                    Cancel);
                added.Wait(TimeSpan.FromMilliseconds(500), Cancel);
            };

            sources.Remove(id);
            var source = await second.ShouldNotBeNull();

            source.Id.ShouldBe(id);
            sources.List().Select(s => s.Endpoint).ShouldBe([Zweite]);
            store.LoadSources().Select(s => s.Endpoint).ShouldBe([Zweite]);
        }
        finally
        {
            Drop(folder);
        }
    }

    [Fact]
    public void A_removal_does_not_hit_a_source_that_took_the_id_in_the_meantime()
    {
        // Zwischen dem Nachsehen und dem Entfernen kann ein anderer Aufruf die Quelle entfernt und unter ihrer
        // Kennung eine neue angelegt haben. Die ist nicht gemeint.
        var folder = Folder();
        try
        {
            using var store = new SqliteSourceStore(folder);
            using var sources = Manager(folder, store);
            var id = sources.Add(Compatible()).Id;
            var meanwhile = true;
            sources.UsedByProfile = _ =>
            {
                if (meanwhile)
                {
                    meanwhile = false;
                    sources.Remove(id);
                    sources.Add(Compatible(Zweite)).Id.ShouldBe(id);
                }

                return false;
            };

            Should.Throw<RpcException>(() => sources.Remove(id)).Code.ShouldBe(ErrorCodes.SourceInvalid);

            sources.List().Select(s => s.Endpoint).ShouldBe([Zweite]);
            store.LoadSources().Select(s => s.Endpoint).ShouldBe([Zweite]);
        }
        finally
        {
            Drop(folder);
        }
    }

    [Fact]
    public async Task A_source_is_not_removed_while_its_key_is_being_changed()
    {
        // Sonst ginge ein Schlüssel, der für diese Quelle eingegeben wurde, an eine, die inzwischen unter
        // ihrer Kennung entstanden ist.
        var folder = Folder();
        try
        {
            using var store = new SqliteSourceStore(folder);
            using var sources = Manager(folder, store);
            using var removed = new ManualResetEventSlim();
            var id = sources.Add(Compatible()).Id;
            Task? removal = null;

            var during = sources.WhileKeyed(id, _ =>
            {
                removal = Task.Run(
                    () =>
                    {
                        sources.Remove(id);
                        removed.Set();
                    },
                    Cancel);
                removed.Wait(TimeSpan.FromMilliseconds(500), Cancel);
                return sources.List().Select(s => s.Id).ToArray();
            });
            await removal.ShouldNotBeNull();

            during.ShouldBe([id]);
            sources.List().ShouldBeEmpty();
        }
        finally
        {
            Drop(folder);
        }
    }

    [Fact]
    public async Task A_call_that_fails_in_the_store_is_answered_with_an_error()
    {
        // Ohne Antwort wartete der Aufrufer, bis seine Verbindung endet, und wüsste nicht, dass nichts geschah.
        var folder = Folder();
        try
        {
            await using var hub = new HubFixture(folder);
            var client = await hub.ConnectAsync();
            Sql(folder, "DROP TABLE sources");

            var error = await Should.ThrowAsync<RpcException>(
                () => client.AddSourceAsync(Compatible(), Cancel).WaitAsync(TimeSpan.FromSeconds(10), Cancel));

            error.Code.ShouldBe(ErrorCodes.InternalError);
            error.Message.ShouldNotContain("sources");
            (await client.ListSourcesAsync(Cancel)).ShouldBeEmpty();
        }
        finally
        {
            Drop(folder);
        }
    }
}
