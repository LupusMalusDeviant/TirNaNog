using System.Text.Json;
using Microsoft.Data.Sqlite;
using TirNaNog.Core;
using TirNaNog.Protocol;

namespace TirNaNog.Dienst;

/// <summary>
/// Ablage der eigenen Profile in <c>DataDir\tirnanog.db</c>. Abgelegt wird, was der Nutzer festgelegt hat,
/// und die zuletzt gesehene Abrechnung; ob ein Profil startbar ist, rechnet der Dienst jedes Mal neu.
/// Zugangsdaten gehören nicht hinein: die Regeln lassen sie nicht in ein Profil (Vertrag 0004, Regel 23).
/// Ein Profil, das älter ist als eine Regel, kann trotzdem welche tragen; der Dienst gibt sie nicht heraus
/// und startet nichts damit (N46).
/// </summary>
public sealed class SqliteProfileStore : IDisposable
{
    private readonly Lock _lock = new();
    private readonly SqliteConnection _connection;

    public SqliteProfileStore(string dataDir)
    {
        Directory.CreateDirectory(dataDir);
        _connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(dataDir, "tirnanog.db"),
            Pooling = false,
        }.ToString());
        _connection.Open();
        using var command = _connection.CreateCommand();

        // Was ein Profil einmal enthielt, soll mit dem Ändern oder Löschen aus der Datei verschwinden, nicht
        // als Rest in einer freien Seite liegen bleiben (Vertrag 0004, N46).
        command.CommandText = "PRAGMA secure_delete = ON";
        command.ExecuteNonQuery();
        command.CommandText = "CREATE TABLE IF NOT EXISTS profiles (id TEXT PRIMARY KEY, json TEXT NOT NULL)";
        command.ExecuteNonQuery();
    }

    public IReadOnlyList<Profile> LoadAll()
    {
        var profiles = new List<Profile>();
        lock (_lock)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = "SELECT json FROM profiles ORDER BY id";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                try
                {
                    if (JsonSerializer.Deserialize(reader.GetString(0), ProtocolJson.Default.Profile) is { } profile)
                    {
                        profiles.Add(profile);
                    }
                }
                catch (JsonException)
                {
                    // Eine unlesbare Zeile kostet ein Profil in der Liste, nicht den Start des Dienstes.
                }
            }
        }

        return profiles;
    }

    public void Save(Profile profile)
    {
        // Was sich von selbst ändert, gehört nicht in die Ablage.
        var stored = profile with { Startable = false, Reason = null, BuiltIn = false };
        lock (_lock)
        {
            using var command = _connection.CreateCommand();
            command.CommandText =
                "INSERT INTO profiles (id, json) VALUES ($id, $json) ON CONFLICT(id) DO UPDATE SET json = excluded.json";
            command.Parameters.AddWithValue("$id", stored.Id);
            command.Parameters.AddWithValue("$json", JsonSerializer.Serialize(stored, ProtocolJson.Default.Profile));
            command.ExecuteNonQuery();
        }
    }

    public void Delete(string profileId)
    {
        lock (_lock)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = "DELETE FROM profiles WHERE id = $id";
            command.Parameters.AddWithValue("$id", profileId);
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
