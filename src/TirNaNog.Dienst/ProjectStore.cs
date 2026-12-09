using System.Text.Json;
using Microsoft.Data.Sqlite;
using TirNaNog.Core;
using TirNaNog.Protocol;

namespace TirNaNog.Dienst;

/// <summary>Ein Worktree, den der Hub angelegt hat; nur solche entfernt er (Vertrag 0004, Regel 9).</summary>
public sealed record ManagedWorktree(string Path, string Branch);

/// <summary>
/// Ablage der Projekte und der vom Hub angelegten Worktrees in <c>DataDir\tirnanog.db</c>. Vom Projekt wird
/// nur abgelegt, was der Nutzer festgelegt hat; Git-Stand und Sitzungszahl rechnet der Dienst jedes Mal neu.
/// </summary>
public sealed class SqliteProjectStore : IDisposable
{
    private readonly Lock _lock = new();
    private readonly SqliteConnection _connection;

    public SqliteProjectStore(string dataDir)
    {
        Directory.CreateDirectory(dataDir);
        _connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(dataDir, "tirnanog.db"),
            Pooling = false,
        }.ToString());
        _connection.Open();
        Execute("CREATE TABLE IF NOT EXISTS projects (id TEXT PRIMARY KEY, json TEXT NOT NULL)");
        Execute("CREATE TABLE IF NOT EXISTS worktrees (path TEXT PRIMARY KEY COLLATE NOCASE, branch TEXT NOT NULL)");
    }

    public IReadOnlyList<Project> LoadProjects()
    {
        var projects = new List<Project>();
        lock (_lock)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = "SELECT json FROM projects ORDER BY id";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                try
                {
                    if (JsonSerializer.Deserialize(reader.GetString(0), ProtocolJson.Default.Project) is { } project)
                    {
                        projects.Add(project);
                    }
                }
                catch (JsonException)
                {
                    // Eine unlesbare Zeile kostet ein Projekt in der Liste, nicht den Start des Dienstes.
                }
            }
        }

        return projects;
    }

    public void SaveProject(Project project)
    {
        // Was sich von selbst ändert, gehört nicht in die Ablage.
        var stored = project with { Git = null, Brokkr = null, Sessions = 0, Exists = true };
        lock (_lock)
        {
            using var command = _connection.CreateCommand();
            command.CommandText =
                "INSERT INTO projects (id, json) VALUES ($id, $json) ON CONFLICT(id) DO UPDATE SET json = excluded.json";
            command.Parameters.AddWithValue("$id", stored.Id);
            command.Parameters.AddWithValue("$json", JsonSerializer.Serialize(stored, ProtocolJson.Default.Project));
            command.ExecuteNonQuery();
        }
    }

    public void DeleteProject(string projectId)
    {
        lock (_lock)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = "DELETE FROM projects WHERE id = $id";
            command.Parameters.AddWithValue("$id", projectId);
            command.ExecuteNonQuery();
        }
    }

    public IReadOnlyList<ManagedWorktree> LoadWorktrees()
    {
        var worktrees = new List<ManagedWorktree>();
        lock (_lock)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = "SELECT path, branch FROM worktrees ORDER BY path";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                worktrees.Add(new ManagedWorktree(reader.GetString(0), reader.GetString(1)));
            }
        }

        return worktrees;
    }

    public void SaveWorktree(ManagedWorktree worktree)
    {
        lock (_lock)
        {
            using var command = _connection.CreateCommand();
            command.CommandText =
                "INSERT INTO worktrees (path, branch) VALUES ($path, $branch) "
                + "ON CONFLICT(path) DO UPDATE SET branch = excluded.branch";
            command.Parameters.AddWithValue("$path", worktree.Path);
            command.Parameters.AddWithValue("$branch", worktree.Branch);
            command.ExecuteNonQuery();
        }
    }

    public void DeleteWorktree(string path)
    {
        lock (_lock)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = "DELETE FROM worktrees WHERE path = $path";
            command.Parameters.AddWithValue("$path", path);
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
