using System.Text.Json;
using Microsoft.Data.Sqlite;
using TirNaNog.Core;
using TirNaNog.Protocol;

namespace TirNaNog.Dienst;

/// <summary>Ablage der Sitzungen, damit die Liste einen Neustart des Dienstes übersteht.</summary>
public interface ISessionStore : IDisposable
{
    IReadOnlyList<Session> LoadAll();

    void Save(Session session);

    void Delete(string sessionId);
}

/// <summary>SQLite in <c>DataDir\tirnanog.db</c>: eine Zeile je Sitzung, der Inhalt als Protokoll-JSON.</summary>
public sealed class SqliteSessionStore : ISessionStore
{
    private readonly Lock _lock = new();
    private readonly SqliteConnection _connection;

    public SqliteSessionStore(string dataDir)
    {
        Directory.CreateDirectory(dataDir);
        _connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(dataDir, "tirnanog.db"),
            Pooling = false,
        }.ToString());
        _connection.Open();
        Execute("CREATE TABLE IF NOT EXISTS sessions (id TEXT PRIMARY KEY, json TEXT NOT NULL)");
    }

    public IReadOnlyList<Session> LoadAll()
    {
        var sessions = new List<Session>();
        lock (_lock)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = "SELECT json FROM sessions ORDER BY id";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                try
                {
                    if (JsonSerializer.Deserialize(reader.GetString(0), ProtocolJson.Default.Session) is { } session)
                    {
                        sessions.Add(session);
                    }
                }
                catch (JsonException)
                {
                    // Eine unlesbare Zeile kostet eine Sitzung in der Liste, nicht den Start des Dienstes.
                }
            }
        }

        return sessions;
    }

    public void Save(Session session)
    {
        lock (_lock)
        {
            using var command = _connection.CreateCommand();
            command.CommandText =
                "INSERT INTO sessions (id, json) VALUES ($id, $json) ON CONFLICT(id) DO UPDATE SET json = excluded.json";
            command.Parameters.AddWithValue("$id", session.Id);
            command.Parameters.AddWithValue("$json", JsonSerializer.Serialize(session, ProtocolJson.Default.Session));
            command.ExecuteNonQuery();
        }
    }

    public void Delete(string sessionId)
    {
        lock (_lock)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = "DELETE FROM sessions WHERE id = $id";
            command.Parameters.AddWithValue("$id", sessionId);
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

    private void Execute(string sql)
    {
        using var command = _connection.CreateCommand();
#pragma warning disable CA2100 // Der Text ist eine Konstante aus diesem Typ, nie eine Eingabe.
        command.CommandText = sql;
#pragma warning restore CA2100
        command.ExecuteNonQuery();
    }
}
