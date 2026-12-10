using Microsoft.Data.Sqlite;
using TirNaNog.Core;

namespace TirNaNog.Dienst;

/// <summary>
/// Was der Abgleich sich merkt, in <c>DataDir\tirnanog.db</c> (Vertrag 0006, Regel 13): die Namen der Skills,
/// die der Nutzer ausgenommen hat. Was der Hub ins Ziel gelegt hat, steht nicht hier, sondern im Verzeichnis
/// im Zielordner selbst. Dazu der eine MCP-Eintrag (Regel 14) und, je CLI, was deren Lesebefehl zuletzt gezeigt
/// hat – nur Namen, Adressen und ob ein Eintrag an ist (Regel 21). Ein Token steht hier nie.
/// </summary>
public sealed class SqliteSyncStore : IDisposable
{
    private readonly Lock _lock = new();
    private readonly SqliteConnection _connection;

    public SqliteSyncStore(string dataDir)
    {
        Directory.CreateDirectory(dataDir);
        _connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(dataDir, "tirnanog.db"),
            Pooling = false,
        }.ToString());
        _connection.Open();
        using var command = _connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS skill_excludes (name TEXT PRIMARY KEY);
            CREATE TABLE IF NOT EXISTS mcp_target (
                id INTEGER PRIMARY KEY CHECK (id = 1), name TEXT NOT NULL, url TEXT NOT NULL, token_variable TEXT);
            CREATE TABLE IF NOT EXISTS mcp_seen (harness_id TEXT PRIMARY KEY, servers TEXT, problem TEXT);
            """;
        command.ExecuteNonQuery();
    }

    /// <summary>Der Eintrag, den jede CLI bekommen soll; null, solange keiner festgelegt ist.</summary>
    public McpTarget? Target()
    {
        lock (_lock)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = "SELECT name, url, token_variable FROM mcp_target WHERE id = 1";
            using var reader = command.ExecuteReader();
            return reader.Read()
                ? new McpTarget(reader.GetString(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2))
                : null;
        }
    }

    public void SetTarget(McpTarget target)
    {
        lock (_lock)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = """
                INSERT INTO mcp_target (id, name, url, token_variable) VALUES (1, $name, $url, $variable)
                ON CONFLICT(id) DO UPDATE SET name = excluded.name, url = excluded.url, token_variable = excluded.token_variable
                """;
            command.Parameters.AddWithValue("$name", target.Name);
            command.Parameters.AddWithValue("$url", target.Url);
            command.Parameters.AddWithValue("$variable", (object?)target.TokenVariable ?? DBNull.Value);
            command.ExecuteNonQuery();
        }
    }

    /// <summary>Was der Lesebefehl einer CLI zuletzt gezeigt hat; null, wenn sie noch nie gefragt wurde.</summary>
    /// <returns><c>Servers</c>: die Einträge als JSON; null, wenn das Lesen gescheitert ist (Grund in <c>Problem</c>).</returns>
    public (string? Servers, string? Problem)? Seen(string harnessId)
    {
        lock (_lock)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = "SELECT servers, problem FROM mcp_seen WHERE harness_id = $id";
            command.Parameters.AddWithValue("$id", harnessId);
            using var reader = command.ExecuteReader();
            return reader.Read()
                ? (reader.IsDBNull(0) ? null : reader.GetString(0), reader.IsDBNull(1) ? null : reader.GetString(1))
                : null;
        }
    }

    public void SetSeen(string harnessId, string? servers, string? problem)
    {
        lock (_lock)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = """
                INSERT INTO mcp_seen (harness_id, servers, problem) VALUES ($id, $servers, $problem)
                ON CONFLICT(harness_id) DO UPDATE SET servers = excluded.servers, problem = excluded.problem
                """;
            command.Parameters.AddWithValue("$id", harnessId);
            command.Parameters.AddWithValue("$servers", (object?)servers ?? DBNull.Value);
            command.Parameters.AddWithValue("$problem", (object?)problem ?? DBNull.Value);
            command.ExecuteNonQuery();
        }
    }

    public void ClearSeen()
    {
        lock (_lock)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = "DELETE FROM mcp_seen";
            command.ExecuteNonQuery();
        }
    }

    public IReadOnlySet<string> Excluded()
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        lock (_lock)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = "SELECT name FROM skill_excludes";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                names.Add(reader.GetString(0));
            }
        }

        return names;
    }

    public void SetExcluded(string name, bool excluded)
    {
        lock (_lock)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = excluded
                ? "INSERT INTO skill_excludes (name) VALUES ($name) ON CONFLICT(name) DO NOTHING"
                : "DELETE FROM skill_excludes WHERE name = $name";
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
}
