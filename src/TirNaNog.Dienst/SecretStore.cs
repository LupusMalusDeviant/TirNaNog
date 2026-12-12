using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using TirNaNog.Core;

namespace TirNaNog.Dienst;

/// <summary>Warum der Schlüsselspeicher etwas nicht tut (Vertrag 0009).</summary>
public enum SecretStoreError
{
    /// <summary>Auf diesem System fehlen die Verfahren, oder die Ablage des Speichers ist beschädigt.</summary>
    Unavailable,

    /// <summary>Es gibt noch keinen Speicher: kein Passwort gesetzt.</summary>
    NoStore,

    /// <summary>Der Speicher ist zu.</summary>
    Locked,

    WrongPassword,

    /// <summary>Nach zu vielen falschen Passwörtern ist der nächste Versuch noch nicht dran.</summary>
    Wait,

    /// <summary>Das neue Passwort hat nicht die verlangte Form.</summary>
    InvalidPassword,

    /// <summary>Zum Ändern des Passworts fehlt das bisherige.</summary>
    CurrentRequired,

    /// <summary>Der Schlüssel hat nicht die verlangte Form.</summary>
    InvalidKey,
}

/// <summary>Der Schlüsselspeicher lehnt ab. Die Meldung nennt nie einen Schlüssel und nie ein Passwort.</summary>
public sealed class SecretStoreException : Exception
{
    public SecretStoreException()
        : this(SecretStoreError.Unavailable, "Der Schlüsselspeicher steht nicht bereit.")
    {
    }

    public SecretStoreException(string message)
        : this(SecretStoreError.Unavailable, message)
    {
    }

    public SecretStoreException(string message, Exception innerException)
        : base(message, innerException)
    {
        Error = SecretStoreError.Unavailable;
    }

    public SecretStoreException(SecretStoreError error, string message)
        : base(message)
    {
        Error = error;
    }

    public SecretStoreError Error { get; }
}

/// <summary>Was der Speicher zum Schlüssel einer Quelle sagen kann.</summary>
public enum StoredKeyState
{
    /// <summary>Für diese Quelle ist nichts gespeichert.</summary>
    Missing,

    /// <summary>Gespeichert, aber der Speicher ist zu.</summary>
    Locked,

    /// <summary>Gespeichert, aber der Wert lässt sich nicht lesen: beschädigt oder unter eine andere Quelle geschoben.</summary>
    Unreadable,

    Readable,
}

/// <summary>
/// Der Schlüsselspeicher des Hubs in <c>DataDir\tirnanog.db</c> (Vertrag 0009, Regel 1 und 2). Die Schlüssel
/// der Quellen liegen mit AES-256-GCM verschlüsselt unter einem zufälligen Hauptschlüssel; die Kennung der
/// Quelle geht als Zusatzwert in die Verschlüsselung ein. Der Hauptschlüssel liegt nur verpackt in der
/// Ablage, unter einem Schlüssel aus dem Passwort des Nutzers (PBKDF2 mit HMAC-SHA-256). Das Passwort
/// selbst wird nirgends abgelegt. Alle Verfahren kommen aus der Laufzeit, nichts vom Betriebssystem: der
/// Speicher arbeitet auf jedem System gleich, und ein kopierter Datenordner öffnet sich mit demselben
/// Passwort.
/// </summary>
/// <remarks>
/// Nach jedem Start ist der Speicher zu. Offen hält diese Klasse den Hauptschlüssel im Speicher des
/// Prozesses, bis <see cref="Lock"/> oder <see cref="Dispose"/> ihn überschreibt.
/// </remarks>
public sealed class SecretStore : IDisposable
{
    /// <summary>Runden für den Schlüssel aus dem Passwort; ein neu gesetztes Passwort bekommt immer diese Zahl.</summary>
    public const int Iterations = 600_000;

    private const int MaxIterations = 10_000_000;
    private const int Format = 1;
    private const int KeyBytes = 32;
    private const int SaltBytes = 16;
    private const int NonceBytes = 12;
    private const int TagBytes = 16;

    private static readonly byte[] VaultContext = "tirnanog-vault-v1"u8.ToArray();

    private readonly System.Threading.Lock _gate = new();
    private readonly SqliteConnection _connection;
    private readonly TimeProvider _time;
    private byte[]? _master;
    private int _failed;
    private DateTimeOffset _notBefore = DateTimeOffset.MinValue;

    public SecretStore(string dataDir, TimeProvider? time = null)
    {
        _time = time ?? TimeProvider.System;
        Directory.CreateDirectory(dataDir);
        _connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(dataDir, "tirnanog.db"),
            Pooling = false,
        }.ToString());
        _connection.Open();
        Execute(
            "CREATE TABLE IF NOT EXISTS secret_vault (id INTEGER PRIMARY KEY CHECK (id = 1), format INTEGER NOT NULL, "
            + "salt BLOB NOT NULL, iterations INTEGER NOT NULL, wrapped BLOB NOT NULL, created_at TEXT NOT NULL)");
        Execute("CREATE TABLE IF NOT EXISTS source_keys (source_id TEXT PRIMARY KEY, value BLOB NOT NULL, set_at TEXT NOT NULL)");
    }

    /// <summary>Stand und Zahl der gespeicherten Schlüssel; die Zahl kennt der Speicher auch, wenn er zu ist.</summary>
    public SecretStoreStatus Status()
    {
        lock (_gate)
        {
            var state = LoadVault() is null ? SecretStoreState.None
                : _master is null ? SecretStoreState.Locked
                : SecretStoreState.Open;
            return new SecretStoreStatus(state, (int)Count("SELECT COUNT(*) FROM source_keys"));
        }
    }

    /// <summary>
    /// Legt den Speicher mit diesem Passwort an oder ändert das Passwort; danach ist er offen. Zum Ändern
    /// gehört das bisherige Passwort, auch wenn der Speicher offen ist.
    /// </summary>
    public void SetPassword(string? password, string? current = null)
    {
        lock (_gate)
        {
            RequireProcedures();
            if (SecretRules.PasswordProblem(password) is { } problem)
            {
                throw new SecretStoreException(SecretStoreError.InvalidPassword, problem);
            }

            byte[] master;
            if (LoadVault() is { } vault)
            {
                if (current is null)
                {
                    throw new SecretStoreException(
                        SecretStoreError.CurrentRequired, "Zum Ändern des Passworts gehört das bisherige Passwort.");
                }

                master = Open(vault, current);
            }
            else
            {
                master = RandomNumberGenerator.GetBytes(KeyBytes);

                // Ohne Speicher kann es keine lesbaren Werte geben; Reste eines früheren gehen mit.
                Execute("DELETE FROM source_keys");
            }

            var salt = RandomNumberGenerator.GetBytes(SaltBytes);
            var kek = Derive(password!, salt, Iterations);
            try
            {
                SaveVault(salt, Iterations, Seal(kek, master, VaultContext));
            }
            finally
            {
                CryptographicOperations.ZeroMemory(kek);
            }

            Hold(master);
        }
    }

    /// <summary>Schließt den Speicher auf, bis <see cref="Lock"/> gerufen wird oder der Dienst endet.</summary>
    public void Unlock(string? password)
    {
        lock (_gate)
        {
            RequireProcedures();
            var vault = LoadVault() ?? throw NoStore();
            Hold(Open(vault, password ?? string.Empty));
        }
    }

    /// <summary>Schließt den Speicher zu und überschreibt den Hauptschlüssel im Speicher des Prozesses.</summary>
    public void Lock()
    {
        lock (_gate)
        {
            Hold(null);
        }
    }

    /// <summary>
    /// Leert den Speicher: alle Schlüssel und das Passwort. Geht auch, wenn er zu ist – das ist der Weg nach
    /// einem vergessenen Passwort (Regel 10).
    /// </summary>
    public void Reset()
    {
        lock (_gate)
        {
            Execute("DELETE FROM source_keys");
            Execute("DELETE FROM secret_vault");
            Hold(null);
            _failed = 0;
            _notBefore = DateTimeOffset.MinValue;
        }
    }

    /// <summary>
    /// Speichert den Schlüssel einer Quelle und ersetzt einen vorhandenen; der Speicher muss offen sein.
    /// Liefert, wann gespeichert wurde.
    /// </summary>
    public DateTimeOffset SetKey(string sourceId, string? key)
    {
        lock (_gate)
        {
            RequireProcedures();
            var value = SecretRules.NormalizeKey(key, out var problem)
                ?? throw new SecretStoreException(SecretStoreError.InvalidKey, problem ?? "Der Schlüssel hat nicht die verlangte Form.");
            var master = _master ?? throw (LoadVault() is null ? NoStore() : Closed());
            var plain = Encoding.UTF8.GetBytes(value);
            byte[] sealedValue;
            try
            {
                sealedValue = Seal(master, plain, SourceContext(sourceId));
            }
            finally
            {
                CryptographicOperations.ZeroMemory(plain);
            }

            var now = _time.GetUtcNow();
            using var command = _connection.CreateCommand();
            command.CommandText =
                "INSERT INTO source_keys (source_id, value, set_at) VALUES ($id, $value, $at) "
                + "ON CONFLICT(source_id) DO UPDATE SET value = excluded.value, set_at = excluded.set_at";
            command.Parameters.AddWithValue("$id", sourceId);
            command.Parameters.AddWithValue("$value", sealedValue);
            command.Parameters.AddWithValue("$at", now.ToString("O", CultureInfo.InvariantCulture));
            command.ExecuteNonQuery();
            return now;
        }
    }

    /// <summary>Löscht den Schlüssel einer Quelle; geht auch bei geschlossenem Speicher. false: es gab keinen.</summary>
    public bool ClearKey(string sourceId)
    {
        lock (_gate)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = "DELETE FROM source_keys WHERE source_id = $id";
            command.Parameters.AddWithValue("$id", sourceId);
            return command.ExecuteNonQuery() > 0;
        }
    }

    /// <summary>Für welche Quellen ein Schlüssel gespeichert ist und seit wann; nie ein Wert.</summary>
    public IReadOnlyDictionary<string, DateTimeOffset> Stored()
    {
        var stored = new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);
        lock (_gate)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = "SELECT source_id, set_at FROM source_keys";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                stored[reader.GetString(0)] = DateTimeOffset.TryParse(
                    reader.GetString(1), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at)
                    ? at
                    : DateTimeOffset.MinValue;
            }
        }

        return stored;
    }

    /// <summary>
    /// Liest den Schlüssel einer Quelle. Nur für den Start einer Sitzung, die an diese Quelle gebunden ist
    /// (Regel 4); <paramref name="value"/> ist nur bei <see cref="StoredKeyState.Readable"/> gesetzt.
    /// </summary>
    public StoredKeyState TryRead(string sourceId, out string? value) => Read(sourceId, out value, out _);

    /// <summary>
    /// Was der Speicher zum Schlüssel einer Quelle sagt und seit wann er dort liegt, ohne den Wert
    /// herauszugeben: für die Anzeige an der Quelle.
    /// </summary>
    public (StoredKeyState State, DateTimeOffset? SetAt) Probe(string sourceId)
    {
        var state = Read(sourceId, out _, out var setAt);
        return (state, setAt);
    }

    private StoredKeyState Read(string sourceId, out string? value, out DateTimeOffset? setAt)
    {
        value = null;
        setAt = null;
        lock (_gate)
        {
            byte[]? sealedValue = null;
            using (var command = _connection.CreateCommand())
            {
                command.CommandText = "SELECT value, set_at FROM source_keys WHERE source_id = $id";
                command.Parameters.AddWithValue("$id", sourceId);
                using var reader = command.ExecuteReader();
                if (reader.Read())
                {
                    sealedValue = reader.GetFieldValue<byte[]>(0);
                    setAt = DateTimeOffset.TryParse(
                        reader.GetString(1), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at)
                        ? at
                        : null;
                }
            }

            if (sealedValue is null)
            {
                return StoredKeyState.Missing;
            }

            if (_master is null)
            {
                return StoredKeyState.Locked;
            }

            if (!AesGcm.IsSupported || Unseal(_master, sealedValue, SourceContext(sourceId)) is not { } plain)
            {
                return StoredKeyState.Unreadable;
            }

            try
            {
                value = Encoding.UTF8.GetString(plain);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(plain);
            }

            return StoredKeyState.Readable;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            Hold(null);
            _connection.Dispose();
        }
    }

    private static SecretStoreException NoStore() => new(
        SecretStoreError.NoStore, "Es gibt noch keinen Schlüsselspeicher. Setze zuerst ein Passwort dafür.");

    private static SecretStoreException Closed() => new(
        SecretStoreError.Locked, "Der Schlüsselspeicher ist zu. Schließe ihn zuerst mit dem Passwort auf.");

    private static SecretStoreException Damaged() => new(
        SecretStoreError.Unavailable,
        "Die Ablage des Schlüsselspeichers ist beschädigt. Leere den Speicher und trage die Schlüssel neu ein.");

    private static void RequireProcedures()
    {
        if (!AesGcm.IsSupported)
        {
            throw new SecretStoreException(
                SecretStoreError.Unavailable,
                "Auf diesem System fehlt das Verfahren AES-GCM; den Schlüsselspeicher gibt es hier nicht. "
                + "Der Weg über die Umgebungsvariable bleibt.");
        }
    }

    /// <summary>Der Zusatzwert eines gespeicherten Schlüssels: unter einer anderen Quelle lässt er sich nicht lesen.</summary>
    private static byte[] SourceContext(string sourceId) => Encoding.UTF8.GetBytes("tirnanog-source-key-v1:" + sourceId);

    private static byte[] Derive(string password, byte[] salt, int iterations)
    {
        var bytes = Encoding.UTF8.GetBytes(password);
        try
        {
            return Rfc2898DeriveBytes.Pbkdf2(bytes, salt, iterations, HashAlgorithmName.SHA256, KeyBytes);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    /// <summary>Verschlüsselt zu Nonce, Prüfwert und Geheimtext in einem Stück.</summary>
    private static byte[] Seal(byte[] key, byte[] plain, byte[] context)
    {
        var sealedValue = new byte[NonceBytes + TagBytes + plain.Length];
        var nonce = sealedValue.AsSpan(0, NonceBytes);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(key, TagBytes);
        aes.Encrypt(nonce, plain, sealedValue.AsSpan(NonceBytes + TagBytes), sealedValue.AsSpan(NonceBytes, TagBytes), context);
        return sealedValue;
    }

    /// <summary>Das Gegenstück zu <see cref="Seal"/>; null, wenn Schlüssel, Zusatzwert oder Inhalt nicht passen.</summary>
    private static byte[]? Unseal(byte[] key, byte[] sealedValue, byte[] context)
    {
        if (sealedValue.Length < NonceBytes + TagBytes)
        {
            return null;
        }

        var plain = new byte[sealedValue.Length - NonceBytes - TagBytes];
        try
        {
            using var aes = new AesGcm(key, TagBytes);
            aes.Decrypt(
                sealedValue.AsSpan(0, NonceBytes),
                sealedValue.AsSpan(NonceBytes + TagBytes),
                sealedValue.AsSpan(NonceBytes, TagBytes),
                plain,
                context);
            return plain;
        }
        catch (CryptographicException)
        {
            CryptographicOperations.ZeroMemory(plain);
            return null;
        }
    }

    /// <summary>
    /// Packt den Hauptschlüssel mit dem Passwort aus. Zählt falsche Passwörter und weist einen Versuch ab,
    /// der vor Ablauf der Wartezeit kommt (Vertrag 0009, „Methoden"). Nur unter <see cref="_gate"/> aufrufen.
    /// </summary>
    private byte[] Open(Vault vault, string password)
    {
        if (vault.Format != Format
            || vault.Iterations is < 1 or > MaxIterations
            || vault.Salt.Length == 0
            || vault.Wrapped.Length != NonceBytes + TagBytes + KeyBytes)
        {
            throw Damaged();
        }

        var now = _time.GetUtcNow();
        if (now < _notBefore)
        {
            var seconds = (int)Math.Ceiling((_notBefore - now).TotalSeconds);
            throw new SecretStoreException(
                SecretStoreError.Wait,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Zu viele falsche Passwörter. Der nächste Versuch geht in {seconds} {(seconds == 1 ? "Sekunde" : "Sekunden")}."));
        }

        var kek = Derive(password, vault.Salt, vault.Iterations);
        byte[]? master;
        try
        {
            master = Unseal(kek, vault.Wrapped, VaultContext);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(kek);
        }

        if (master is null)
        {
            _failed++;
            _notBefore = now + SecretRules.DelayAfter(_failed);
            throw new SecretStoreException(SecretStoreError.WrongPassword, "Das Passwort stimmt nicht.");
        }

        _failed = 0;
        _notBefore = DateTimeOffset.MinValue;
        return master;
    }

    /// <summary>Hält den Hauptschlüssel oder gibt ihn auf; der alte wird überschrieben. Nur unter <see cref="_gate"/>.</summary>
    private void Hold(byte[]? master)
    {
        if (_master is not null && !ReferenceEquals(_master, master))
        {
            CryptographicOperations.ZeroMemory(_master);
        }

        _master = master;
    }

    private Vault? LoadVault()
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "SELECT format, salt, iterations, wrapped FROM secret_vault WHERE id = 1";
        using var reader = command.ExecuteReader();
        return reader.Read()
            ? new Vault(reader.GetInt32(0), reader.GetFieldValue<byte[]>(1), reader.GetInt32(2), reader.GetFieldValue<byte[]>(3))
            : null;
    }

    private void SaveVault(byte[] salt, int iterations, byte[] wrapped)
    {
        using var command = _connection.CreateCommand();
        command.CommandText =
            "INSERT INTO secret_vault (id, format, salt, iterations, wrapped, created_at) VALUES (1, $format, $salt, $iterations, $wrapped, $at) "
            + "ON CONFLICT(id) DO UPDATE SET format = excluded.format, salt = excluded.salt, iterations = excluded.iterations, "
            + "wrapped = excluded.wrapped";
        command.Parameters.AddWithValue("$format", Format);
        command.Parameters.AddWithValue("$salt", salt);
        command.Parameters.AddWithValue("$iterations", iterations);
        command.Parameters.AddWithValue("$wrapped", wrapped);
        command.Parameters.AddWithValue("$at", _time.GetUtcNow().ToString("O", CultureInfo.InvariantCulture));
        command.ExecuteNonQuery();
    }

    private long Count(string sql)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar() is long count ? count : 0;
    }

    private void Execute(string sql)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    /// <summary>Was vom Speicher in der Ablage steht: nie das Passwort, nie der Hauptschlüssel im Klartext.</summary>
    private sealed record Vault(int Format, byte[] Salt, int Iterations, byte[] Wrapped);
}
