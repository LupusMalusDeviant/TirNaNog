using Microsoft.Data.Sqlite;

namespace TirNaNog.Dienst;

/// <summary>
/// Ablage der Beschreibungen, die der Nutzer aufgenommen hat, in <c>DataDir\tirnanog.db</c> (Vertrag 0008,
/// Regel 2), und der Kennungen, die er abgeschaltet hat (Regel 14). Abgelegt wird der Text, wie er kam;
/// geprüft wird er bei jedem Laden neu. Ein Schlüssel kann nicht darin stehen: die Prüfung lässt keinen in
/// eine Beschreibung (Regel 3).
/// </summary>
public sealed class SqliteHarnessStore : IDisposable
{
    private readonly Lock _lock = new();
    private readonly SqliteConnection _connection;

    public SqliteHarnessStore(string dataDir)
    {
        Directory.CreateDirectory(dataDir);
        _connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(dataDir, "tirnanog.db"),
            Pooling = false,
        }.ToString());
        _connection.Open();
        using var command = _connection.CreateCommand();
        command.CommandText = "CREATE TABLE IF NOT EXISTS harness_descriptions (id TEXT PRIMARY KEY, text TEXT NOT NULL)";
        command.ExecuteNonQuery();
        command.CommandText = "CREATE TABLE IF NOT EXISTS harness_disabled (id TEXT PRIMARY KEY)";
        command.ExecuteNonQuery();
    }

    /// <summary>Die Kennungen der abgeschalteten CLIs (Regel 14). Was nicht darin steht, ist an.</summary>
    public IReadOnlyList<string> LoadDisabled()
    {
        var ids = new List<string>();
        lock (_lock)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = "SELECT id FROM harness_disabled ORDER BY id";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                ids.Add(reader.GetString(0));
            }
        }

        return ids;
    }

    public void SetDisabled(string id, bool disabled)
    {
        lock (_lock)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = disabled
                ? "INSERT OR IGNORE INTO harness_disabled (id) VALUES ($id)"
                : "DELETE FROM harness_disabled WHERE id = $id";
            command.Parameters.AddWithValue("$id", id);
            command.ExecuteNonQuery();
        }
    }

    /// <summary>Kennung und Text jeder eigenen Beschreibung, nach Kennung geordnet.</summary>
    public IReadOnlyList<(string Id, string Text)> LoadAll()
    {
        var descriptions = new List<(string, string)>();
        lock (_lock)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = "SELECT id, text FROM harness_descriptions ORDER BY id";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                descriptions.Add((reader.GetString(0), reader.GetString(1)));
            }
        }

        return descriptions;
    }

    public void Save(string id, string text)
    {
        lock (_lock)
        {
            using var command = _connection.CreateCommand();
            command.CommandText =
                "INSERT INTO harness_descriptions (id, text) VALUES ($id, $text) ON CONFLICT(id) DO UPDATE SET text = excluded.text";
            command.Parameters.AddWithValue("$id", id);
            command.Parameters.AddWithValue("$text", text);
            command.ExecuteNonQuery();
        }
    }

    public void Delete(string id)
    {
        lock (_lock)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = "DELETE FROM harness_descriptions WHERE id = $id";
            command.Parameters.AddWithValue("$id", id);
            command.ExecuteNonQuery();
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _connection.Dispose();
        }
    }
}
