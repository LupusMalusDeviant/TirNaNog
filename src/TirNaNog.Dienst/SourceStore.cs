using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using TirNaNog.Core;
using TirNaNog.Protocol;

namespace TirNaNog.Dienst;

/// <summary>
/// Ein Prozess, den der Hub für eine Quelle gestartet hat. Kennung und Startzeit zusammen erkennen ihn nach
/// einem Neustart des Dienstes wieder (Vertrag 0004, E3 a); die Kennung allein vergibt Windows neu.
/// </summary>
public sealed record SourceProcess(int Pid, DateTimeOffset StartedAt);

/// <summary>
/// Ablage der Modell-Quellen in <c>DataDir\tirnanog.db</c>. Von einer Quelle wird nur abgelegt, was der
/// Nutzer festgelegt hat; Zustand, Fassung und Modelle fragt der Dienst jedes Mal neu.
/// </summary>
public sealed class SqliteSourceStore : IDisposable
{
    private readonly Lock _lock = new();
    private readonly SqliteConnection _connection;

    public SqliteSourceStore(string dataDir)
    {
        Directory.CreateDirectory(dataDir);
        _connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(dataDir, "tirnanog.db"),
            Pooling = false,
        }.ToString());
        _connection.Open();
        Execute("CREATE TABLE IF NOT EXISTS sources (id TEXT PRIMARY KEY, json TEXT NOT NULL)");
        Execute("CREATE TABLE IF NOT EXISTS source_processes (id TEXT PRIMARY KEY, pid INTEGER NOT NULL, started_at TEXT NOT NULL)");
        Execute("CREATE TABLE IF NOT EXISTS source_marks (name TEXT PRIMARY KEY)");
    }

    public IReadOnlyList<ModelSource> LoadSources()
    {
        var sources = new List<ModelSource>();
        lock (_lock)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = "SELECT json FROM sources ORDER BY id";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                try
                {
                    if (JsonSerializer.Deserialize(reader.GetString(0), ProtocolJson.Default.ModelSource) is { } source)
                    {
                        sources.Add(source);
                    }
                }
                catch (JsonException)
                {
                    // Eine unlesbare Zeile kostet eine Quelle in der Liste, nicht den Start des Dienstes.
                }
            }
        }

        return sources;
    }

    public void SaveSource(ModelSource source)
    {
        // Was sich von selbst ändert, gehört nicht in die Ablage.
        var stored = source with
        {
            State = SourceState.Unknown,
            StateDetail = null,
            Version = null,
            Managed = false,
            Models = [],
            CheckedAt = null,

            // Woher der Schlüssel käme, rechnet der Dienst aus dem Schlüsselspeicher (Vertrag 0009).
            Key = SourceKeyOrigin.None,
            KeySetAt = null,
            KeyProblem = null,
        };
        lock (_lock)
        {
            using var command = _connection.CreateCommand();
            command.CommandText =
                "INSERT INTO sources (id, json) VALUES ($id, $json) ON CONFLICT(id) DO UPDATE SET json = excluded.json";
            command.Parameters.AddWithValue("$id", stored.Id);
            command.Parameters.AddWithValue("$json", JsonSerializer.Serialize(stored, ProtocolJson.Default.ModelSource));
            command.ExecuteNonQuery();
        }
    }

    public void DeleteSource(string sourceId)
    {
        Delete("DELETE FROM sources WHERE id = $id", sourceId);
        DeleteProcess(sourceId);
    }

    public IReadOnlyDictionary<string, SourceProcess> LoadProcesses()
    {
        var processes = new Dictionary<string, SourceProcess>(StringComparer.Ordinal);
        lock (_lock)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = "SELECT id, pid, started_at FROM source_processes";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                if (DateTimeOffset.TryParse(
                    reader.GetString(2), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var startedAt))
                {
                    processes[reader.GetString(0)] = new SourceProcess(reader.GetInt32(1), startedAt);
                }
            }
        }

        return processes;
    }

    public void SaveProcess(string sourceId, SourceProcess process)
    {
        lock (_lock)
        {
            using var command = _connection.CreateCommand();
            command.CommandText =
                "INSERT INTO source_processes (id, pid, started_at) VALUES ($id, $pid, $at) "
                + "ON CONFLICT(id) DO UPDATE SET pid = excluded.pid, started_at = excluded.started_at";
            command.Parameters.AddWithValue("$id", sourceId);
            command.Parameters.AddWithValue("$pid", process.Pid);
            command.Parameters.AddWithValue("$at", process.StartedAt.ToString("O", CultureInfo.InvariantCulture));
            command.ExecuteNonQuery();
        }
    }

    public void DeleteProcess(string sourceId) => Delete("DELETE FROM source_processes WHERE id = $id", sourceId);

    /// <summary>Hat der Dienst das schon einmal getan? Etwa: Ollama gefunden und als Quelle angelegt.</summary>
    public bool HasMark(string name)
    {
        lock (_lock)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = "SELECT 1 FROM source_marks WHERE name = $name";
            command.Parameters.AddWithValue("$name", name);
            return command.ExecuteScalar() is not null;
        }
    }

    public void SetMark(string name)
    {
        lock (_lock)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = "INSERT OR IGNORE INTO source_marks (name) VALUES ($name)";
            command.Parameters.AddWithValue("$name", name);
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

    private void Delete(string sql, string id)
    {
        lock (_lock)
        {
            using var command = _connection.CreateCommand();
#pragma warning disable CA2100 // Der Text ist eine Konstante aus diesem Typ, nie eine Eingabe.
            command.CommandText = sql;
#pragma warning restore CA2100
            command.Parameters.AddWithValue("$id", id);
            command.ExecuteNonQuery();
        }
    }

    private void Execute(string sql)
    {
        using var command = _connection.CreateCommand();
#pragma warning disable CA2100 // Der Text ist eine Konstante aus diesem Typ, nie eine Eingabe.
        command.CommandText = sql;
#pragma warning restore CA2100
        command.ExecuteNonQuery();
    }
}
