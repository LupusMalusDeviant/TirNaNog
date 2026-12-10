using System.Text.Json;
using Microsoft.Data.Sqlite;
using TirNaNog.Core;
using TirNaNog.Protocol;

namespace TirNaNog.Dienst;

/// <summary>
/// Ablage des letzten Stands je CLI in <c>DataDir\tirnanog.db</c> (Vertrag 0005, Regel 7): eine Zeile je
/// CLI, kein Verlauf. Darin stehen Zahlen, Zeiten, der Name des Tarifs und die Namen der Modellgruppen,
/// sonst nichts (Regel 8).
/// </summary>
public sealed class SqliteUsageStore : IDisposable
{
    private readonly Lock _lock = new();
    private readonly SqliteConnection _connection;

    public SqliteUsageStore(string dataDir)
    {
        Directory.CreateDirectory(dataDir);
        _connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(dataDir, "tirnanog.db"),
            Pooling = false,
        }.ToString());
        _connection.Open();
        using var command = _connection.CreateCommand();
        command.CommandText = "CREATE TABLE IF NOT EXISTS usage (harness TEXT PRIMARY KEY, json TEXT NOT NULL)";
        command.ExecuteNonQuery();
    }

    /// <summary>Die abgelegten Stände; der Zustand darin gilt nicht mehr und wird beim Zeigen neu bestimmt.</summary>
    public IReadOnlyList<UsageReport> LoadAll()
    {
        var reports = new List<UsageReport>();
        lock (_lock)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = "SELECT json FROM usage ORDER BY harness";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                try
                {
                    if (JsonSerializer.Deserialize(reader.GetString(0), ProtocolJson.Default.UsageReport) is { } report)
                    {
                        reports.Add(report);
                    }
                }
                catch (JsonException)
                {
                    // Eine unlesbare Zeile kostet einen alten Stand, nicht den Start des Dienstes.
                }
            }
        }

        return reports;
    }

    public void Save(UsageReport report)
    {
        lock (_lock)
        {
            using var command = _connection.CreateCommand();
            command.CommandText =
                "INSERT INTO usage (harness, json) VALUES ($harness, $json) ON CONFLICT(harness) DO UPDATE SET json = excluded.json";
            command.Parameters.AddWithValue("$harness", report.HarnessId);
            command.Parameters.AddWithValue("$json", JsonSerializer.Serialize(report, ProtocolJson.Default.UsageReport));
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
