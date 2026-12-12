using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using TirNaNog.Core;
using TirNaNog.Dienst;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für den Schlüsselspeicher in der Ablage des Dienstes, gegen Vertrag 0009, Regeln 1, 2, 9, 10 und 11.
/// Jeder Test hat seinen eigenen Datenordner; der wirkliche wird nie berührt. Schlüssel und Passwörter sind
/// erfunden und entstehen zur Laufzeit. Die Rundenzahl senkt kein Test, deshalb schließt jeder so selten
/// auf wie möglich.
/// </summary>
public sealed class SecretStoreTests
{
    private const string Source = "mammut";

    private readonly ManualTime _time = new();

    private static string Folder() => Directory.CreateTempSubdirectory("tirnanog-secrets-").FullName;

    /// <summary>Ein erfundenes Passwort in gültiger Form.</summary>
    private static string Word() => "wort-" + Guid.NewGuid().ToString("N");

    /// <summary>Ein erfundener Schlüssel; sieht nicht aus wie der eines Anbieters.</summary>
    private static string Value() => "wert-" + Guid.NewGuid().ToString("N");

    private SecretStore Store(string folder)
    {
        Assert.SkipUnless(AesGcm.IsSupported, "Auf diesem System fehlt AES-GCM; dort gibt es den Speicher nicht (Vertrag 0009).");
        return new SecretStore(folder, _time);
    }

    private static SecretStoreError Error(Action action) => Should.Throw<SecretStoreException>(action).Error;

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

    private static bool Holds(string folder, string text)
    {
        foreach (var file in Directory.GetFiles(folder))
        {
            var bytes = File.ReadAllBytes(file);
            if (bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes(text)) >= 0
                || bytes.AsSpan().IndexOf(Encoding.Unicode.GetBytes(text)) >= 0)
            {
                return true;
            }
        }

        return false;
    }

    [Fact]
    public void Without_a_password_there_is_no_store()
    {
        using var store = Store(Folder());

        store.Status().ShouldBe(new SecretStoreStatus(SecretStoreState.None, 0));
        Error(() => store.SetKey(Source, Value())).ShouldBe(SecretStoreError.NoStore);
        Error(() => store.Unlock(Word())).ShouldBe(SecretStoreError.NoStore);
        store.TryRead(Source, out var value).ShouldBe(StoredKeyState.Missing);
        value.ShouldBeNull();
    }

    [Fact]
    public void The_first_password_creates_the_store_and_leaves_it_open()
    {
        using var store = Store(Folder());

        store.SetPassword(Word());

        store.Status().ShouldBe(new SecretStoreStatus(SecretStoreState.Open, 0));
    }

    [Fact]
    public void A_password_of_the_wrong_form_creates_nothing()
    {
        using var store = Store(Folder());

        Error(() => store.SetPassword(new string('a', SecretRules.MinPasswordLength - 1))).ShouldBe(SecretStoreError.InvalidPassword);
        Error(() => store.SetPassword(null)).ShouldBe(SecretStoreError.InvalidPassword);

        store.Status().State.ShouldBe(SecretStoreState.None);
    }

    [Fact]
    public void A_stored_key_comes_back_only_for_its_source()
    {
        using var store = Store(Folder());
        store.SetPassword(Word());
        var key = Value();

        var at = store.SetKey(Source, "  " + key + "\r\n");

        at.ShouldBe(_time.GetUtcNow());
        store.TryRead(Source, out var read).ShouldBe(StoredKeyState.Readable);
        read.ShouldBe(key);
        store.TryRead("andere", out var other).ShouldBe(StoredKeyState.Missing);
        other.ShouldBeNull();
        store.Stored().ShouldBe(new Dictionary<string, DateTimeOffset> { [Source] = at });
        store.Status().Keys.ShouldBe(1);
    }

    [Fact]
    public void A_new_key_replaces_the_old_one()
    {
        using var store = Store(Folder());
        store.SetPassword(Word());
        store.SetKey(Source, Value());
        _time.Advance(TimeSpan.FromMinutes(3));
        var second = Value();

        var at = store.SetKey(Source, second);

        store.TryRead(Source, out var read).ShouldBe(StoredKeyState.Readable);
        read.ShouldBe(second);
        store.Stored()[Source].ShouldBe(at);
        store.Status().Keys.ShouldBe(1);
    }

    [Fact]
    public void A_key_of_the_wrong_form_is_refused_and_changes_nothing()
    {
        using var store = Store(Folder());
        store.SetPassword(Word());

        Error(() => store.SetKey(Source, "   ")).ShouldBe(SecretStoreError.InvalidKey);
        Error(() => store.SetKey(Source, null)).ShouldBe(SecretStoreError.InvalidKey);
        Error(() => store.SetKey(Source, "a\nb")).ShouldBe(SecretStoreError.InvalidKey);

        store.Status().Keys.ShouldBe(0);
    }

    [Fact]
    public void After_a_restart_the_store_is_closed_until_the_password_opens_it()
    {
        var folder = Folder();
        var word = Word();
        var key = Value();
        using (var first = Store(folder))
        {
            first.SetPassword(word);
            first.SetKey(Source, key);
        }

        using var store = Store(folder);

        store.Status().ShouldBe(new SecretStoreStatus(SecretStoreState.Locked, 1));
        store.TryRead(Source, out var closed).ShouldBe(StoredKeyState.Locked);
        closed.ShouldBeNull();
        Error(() => store.SetKey(Source, Value())).ShouldBe(SecretStoreError.Locked);

        store.Unlock(word);

        store.Status().State.ShouldBe(SecretStoreState.Open);
        store.TryRead(Source, out var read).ShouldBe(StoredKeyState.Readable);
        read.ShouldBe(key);
    }

    [Fact]
    public void Locking_closes_the_store_and_keeps_the_keys()
    {
        using var store = Store(Folder());
        var word = Word();
        store.SetPassword(word);
        store.SetKey(Source, Value());

        store.Lock();

        store.Status().ShouldBe(new SecretStoreStatus(SecretStoreState.Locked, 1));
        store.TryRead(Source, out _).ShouldBe(StoredKeyState.Locked);
    }

    [Fact]
    public void A_key_can_be_removed_while_the_store_is_closed()
    {
        using var store = Store(Folder());
        store.SetPassword(Word());
        store.SetKey(Source, Value());
        store.Lock();

        store.ClearKey(Source).ShouldBeTrue();
        store.ClearKey(Source).ShouldBeFalse();

        store.Status().Keys.ShouldBe(0);
        store.TryRead(Source, out _).ShouldBe(StoredKeyState.Missing);
    }

    [Fact]
    public void A_wrong_password_opens_nothing_and_its_reason_names_no_password()
    {
        using var store = Store(Folder());
        var word = Word();
        store.SetPassword(word);
        store.Lock();
        var wrong = Word();

        var refused = Should.Throw<SecretStoreException>(() => store.Unlock(wrong));

        refused.Error.ShouldBe(SecretStoreError.WrongPassword);
        refused.Message.ShouldNotContain(wrong);
        refused.Message.ShouldNotContain(word);
        store.Status().State.ShouldBe(SecretStoreState.Locked);
        Error(() => store.Unlock(null)).ShouldBe(SecretStoreError.WrongPassword);
    }

    [Fact]
    public void After_five_wrong_passwords_the_next_try_has_to_wait()
    {
        using var store = Store(Folder());
        var word = Word();
        store.SetPassword(word);
        store.Lock();
        for (var i = 0; i < SecretRules.FreeAttempts; i++)
        {
            Error(() => store.Unlock(Word())).ShouldBe(SecretStoreError.WrongPassword);
        }

        // Auch das richtige Passwort kommt vor Ablauf der Wartezeit nicht durch.
        var early = Should.Throw<SecretStoreException>(() => store.Unlock(word));
        early.Error.ShouldBe(SecretStoreError.Wait);
        early.Message.ShouldContain("in 1 Sekunde.");
        store.Status().State.ShouldBe(SecretStoreState.Locked);

        // Nach einer Sekunde geht ein Versuch; schlägt er fehl, verdoppelt sich die Wartezeit.
        _time.Advance(TimeSpan.FromSeconds(1));
        Error(() => store.Unlock(Word())).ShouldBe(SecretStoreError.WrongPassword);
        Should.Throw<SecretStoreException>(() => store.Unlock(word)).Message.ShouldContain("in 2 Sekunden.");
        _time.Advance(TimeSpan.FromSeconds(1));
        Error(() => store.Unlock(word)).ShouldBe(SecretStoreError.Wait);
        _time.Advance(TimeSpan.FromSeconds(1));

        store.Unlock(word);

        store.Status().State.ShouldBe(SecretStoreState.Open);
    }

    [Fact]
    public void The_right_password_ends_the_count_of_wrong_ones()
    {
        using var store = Store(Folder());
        var word = Word();
        store.SetPassword(word);
        store.Lock();
        for (var i = 0; i < SecretRules.FreeAttempts - 1; i++)
        {
            Error(() => store.Unlock(Word())).ShouldBe(SecretStoreError.WrongPassword);
        }

        store.Unlock(word);
        store.Lock();

        // Vier davor zählen nicht mehr: der nächste falsche Versuch ist wieder der erste.
        Error(() => store.Unlock(Word())).ShouldBe(SecretStoreError.WrongPassword);
        store.Unlock(word);
        store.Status().State.ShouldBe(SecretStoreState.Open);
    }

    [Fact]
    public void Changing_the_password_needs_the_old_one_and_keeps_the_keys()
    {
        var folder = Folder();
        var old = Word();
        var next = Word();
        var key = Value();
        using (var first = Store(folder))
        {
            first.SetPassword(old);
            first.SetKey(Source, key);

            // Auch bei offenem Speicher gehört das bisherige Passwort dazu.
            Error(() => first.SetPassword(next)).ShouldBe(SecretStoreError.CurrentRequired);
            Error(() => first.SetPassword(next, Word())).ShouldBe(SecretStoreError.WrongPassword);
            Error(() => first.SetPassword("zu kurz", old)).ShouldBe(SecretStoreError.InvalidPassword);

            first.SetPassword(next, old);
            first.Status().State.ShouldBe(SecretStoreState.Open);
        }

        using var store = Store(folder);
        Error(() => store.Unlock(old)).ShouldBe(SecretStoreError.WrongPassword);
        store.Unlock(next);
        store.TryRead(Source, out var read).ShouldBe(StoredKeyState.Readable);
        read.ShouldBe(key);
    }

    [Fact]
    public void Resetting_empties_the_store_even_when_it_is_closed()
    {
        var folder = Folder();
        using var store = Store(folder);
        store.SetPassword(Word());
        store.SetKey(Source, Value());
        store.Lock();

        store.Reset();

        store.Status().ShouldBe(new SecretStoreStatus(SecretStoreState.None, 0));
        store.TryRead(Source, out _).ShouldBe(StoredKeyState.Missing);

        // Danach beginnt der Speicher neu, mit einem neuen Passwort und ohne das alte.
        store.SetPassword(Word());
        store.Status().ShouldBe(new SecretStoreStatus(SecretStoreState.Open, 0));
    }

    [Fact]
    public void A_value_moved_under_another_source_cannot_be_read()
    {
        var folder = Folder();
        using var store = Store(folder);
        store.SetPassword(Word());
        store.SetKey(Source, Value());

        Sql(folder, "INSERT INTO source_keys (source_id, value, set_at) SELECT 'andere', value, set_at FROM source_keys WHERE source_id = $id", ("$id", Source));

        store.TryRead("andere", out var moved).ShouldBe(StoredKeyState.Unreadable);
        moved.ShouldBeNull();
        store.TryRead(Source, out _).ShouldBe(StoredKeyState.Readable);
    }

    [Fact]
    public void A_changed_value_cannot_be_read_and_the_others_stay()
    {
        var folder = Folder();
        using var store = Store(folder);
        store.SetPassword(Word());
        store.SetKey(Source, Value());
        var kept = Value();
        store.SetKey("zweite", kept);

        Sql(folder, "UPDATE source_keys SET value = zeroblob(length(value)) WHERE source_id = $id", ("$id", Source));

        store.TryRead(Source, out var changed).ShouldBe(StoredKeyState.Unreadable);
        changed.ShouldBeNull();
        store.TryRead("zweite", out var read).ShouldBe(StoredKeyState.Readable);
        read.ShouldBe(kept);
    }

    [Fact]
    public void A_damaged_store_says_so_instead_of_blaming_the_password()
    {
        var folder = Folder();
        using var store = Store(folder);
        var word = Word();
        store.SetPassword(word);
        store.Lock();

        Sql(folder, "UPDATE secret_vault SET wrapped = zeroblob(7)");

        Error(() => store.Unlock(word)).ShouldBe(SecretStoreError.Unavailable);
        store.Reset();
        store.Status().State.ShouldBe(SecretStoreState.None);
    }

    [Fact]
    public void Neither_a_key_nor_the_password_lies_in_the_data_folder_in_plain_text()
    {
        var folder = Folder();
        var word = Word();
        var key = Value();
        using (var store = Store(folder))
        {
            store.SetPassword(word);
            store.SetKey(Source, key);
        }

        // Die Probe taugt nur, wenn sie etwas findet, das wirklich in der Ablage steht.
        Holds(folder, Source).ShouldBeTrue();
        Holds(folder, key).ShouldBeFalse();
        Holds(folder, word).ShouldBeFalse();
    }

    [Fact]
    public void A_copied_data_folder_opens_with_the_same_password()
    {
        var folder = Folder();
        var word = Word();
        var key = Value();
        using (var first = Store(folder))
        {
            first.SetPassword(word);
            first.SetKey(Source, key);
        }

        var copy = Folder();
        foreach (var file in Directory.GetFiles(folder))
        {
            File.Copy(file, Path.Combine(copy, Path.GetFileName(file)));
        }

        using var store = Store(copy);
        store.Unlock(word);

        store.TryRead(Source, out var read).ShouldBe(StoredKeyState.Readable);
        read.ShouldBe(key);
    }

    [Fact]
    public void Two_stores_with_the_same_password_and_key_hold_different_bytes()
    {
        // Salz und Nonce sind zufällig: aus der Ablage lässt sich nicht ablesen, ob zwei Werte gleich sind.
        var word = Word();
        var key = Value();
        var blobs = new List<string>();
        foreach (var folder in new[] { Folder(), Folder() })
        {
            using (var store = Store(folder))
            {
                store.SetPassword(word);
                store.SetKey(Source, key);
            }

            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = Path.Combine(folder, "tirnanog.db"),
                Pooling = false,
            }.ToString());
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT hex(value) || ':' || (SELECT hex(wrapped) FROM secret_vault) FROM source_keys";
            blobs.Add((string)command.ExecuteScalar()!);
        }

        blobs[0].ShouldNotBe(blobs[1]);
    }

    [Fact]
    public void The_password_gets_at_least_600000_rounds()
    {
        SecretStore.Iterations.ShouldBeGreaterThanOrEqualTo(600_000);
    }
}
