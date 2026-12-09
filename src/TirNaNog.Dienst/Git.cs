using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using TirNaNog.Core;

namespace TirNaNog.Dienst;

/// <summary>Was ein Aufruf von git ergab.</summary>
/// <param name="ExitCode">-1: git fehlt, ließ sich nicht starten oder wurde nach der Frist abgebrochen.</param>
public sealed record GitResult(int ExitCode, string Output, string Error)
{
    public bool Ok => ExitCode == 0;

    /// <summary>Was git zum Fehler gesagt hat, in einer Zeile.</summary>
    public string Message
    {
        get
        {
            var text = Error.Trim().Length > 0 ? Error.Trim() : Output.Trim();
            return text.ReplaceLineEndings(" ");
        }
    }
}

/// <summary>Ein Eintrag aus <c>git worktree list</c>.</summary>
public sealed record GitWorktree(string Path, string? Head, string? Branch);

/// <summary>
/// Die Aufrufe von git, die der Dienst machen darf (Vertrag 0004, Regel 3 und 7 bis 9). Alles andere weist
/// <see cref="Git"/> ab, bevor ein Prozess startet: kein Commit, kein Push, kein Löschen von Zweigen.
/// </summary>
public static class GitCommands
{
    public static readonly IReadOnlyList<string> InsideWorkTree = ["rev-parse", "--is-inside-work-tree"];

    public static readonly IReadOnlyList<string> Head = ["rev-parse", "--short", "HEAD"];

    public static readonly IReadOnlyList<string> CurrentBranch = ["branch", "--show-current"];

    public static readonly IReadOnlyList<string> Status = ["status", "--porcelain"];

    public static readonly IReadOnlyList<string> WorktreeList = ["worktree", "list", "--porcelain", "-z"];

    private static readonly IReadOnlyList<IReadOnlyList<string>> Exact = [InsideWorkTree, Head, CurrentBranch, Status, WorktreeList];

    public static IReadOnlyList<string> WorktreeAdd(string branch, string path, string? @base) =>
        @base is null ? ["worktree", "add", "-b", branch, path] : ["worktree", "add", "-b", branch, path, @base];

    public static IReadOnlyList<string> WorktreeRemove(string path, bool force) =>
        force ? ["worktree", "remove", "--force", path] : ["worktree", "remove", path];

    /// <summary>Ist das einer der erlaubten Aufrufe, in genau der erlaubten Form?</summary>
    public static bool IsAllowed(IReadOnlyList<string> arguments)
    {
        if (Exact.Any(allowed => allowed.SequenceEqual(arguments)))
        {
            return true;
        }

        return arguments switch
        {
            ["worktree", "add", "-b", var branch, var path] => IsBranch(branch) && IsPath(path),
            ["worktree", "add", "-b", var branch, var path, var start] =>
                IsBranch(branch) && IsPath(path) && WorktreeNames.IsSafeBase(start),
            ["worktree", "remove", var path] => IsPath(path),
            ["worktree", "remove", "--force", var path] => IsPath(path),
            _ => false,
        };
    }

    /// <summary>Der Hub legt nur Zweige unter seinem eigenen Präfix an.</summary>
    private static bool IsBranch(string branch) =>
        branch.StartsWith(WorktreeNames.BranchPrefix, StringComparison.Ordinal)
        && branch.Length > WorktreeNames.BranchPrefix.Length
        && branch[WorktreeNames.BranchPrefix.Length..].All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-');

    /// <summary>Ein vollständiger Pfad, den git nicht als Schalter lesen kann.</summary>
    private static bool IsPath(string path) => path.Length > 0 && path[0] != '-' && Path.IsPathFullyQualified(path);
}

/// <summary>
/// Die eine Klasse, die git aufruft (Vertrag 0004). Sie fragt nach dem Stand eines Ordners und legt
/// Worktrees an oder entfernt sie; jeder Aufruf geht durch <see cref="GitCommands.IsAllowed"/>.
/// </summary>
public sealed class Git
{
    /// <summary>Länger darf kein Aufruf dauern (Vertrag 0004, Fehler und Grenzen).</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    private readonly string _program;

    /// <param name="program">Name oder Pfad von git; gesucht wird wie in der Shell.</param>
    public Git(string program = "git")
    {
        _program = program;
    }

    /// <summary>Der Git-Stand des Ordners; null, wenn er kein Arbeitsbaum ist oder git fehlt.</summary>
    public ProjectGit? Info(string folder)
    {
        if (!IsWorkTree(folder))
        {
            return null;
        }

        var head = Run(folder, GitCommands.Head);
        var branch = Run(folder, GitCommands.CurrentBranch);
        var status = Run(folder, GitCommands.Status);
        return new ProjectGit(
            branch.Ok && branch.Output.Trim() is { Length: > 0 } name ? name : null,
            head.Ok && head.Output.Trim() is { Length: > 0 } sha ? sha : null,
            status.Ok && status.Output.Trim().Length > 0);
    }

    public bool IsWorkTree(string folder)
    {
        var inside = Run(folder, GitCommands.InsideWorkTree);
        return inside.Ok && inside.Output.Trim() == "true";
    }

    /// <summary>Alle Worktrees des Repos, der Hauptordner zuerst; null, wenn git die Liste nicht liefert.</summary>
    public IReadOnlyList<GitWorktree>? Worktrees(string folder)
    {
        var list = Run(folder, GitCommands.WorktreeList);
        return list.Ok ? GitOutput.ParseWorktrees(list.Output) : null;
    }

    /// <summary>Die geänderten und neuen Dateien des Arbeitsbaums; leer heißt sauber.</summary>
    public IReadOnlyList<string> Changes(string folder)
    {
        var status = Run(folder, GitCommands.Status);
        return status.Ok ? GitOutput.ParseStatus(status.Output) : [];
    }

    public GitResult AddWorktree(string repo, string path, string branch, string? @base) =>
        Run(repo, GitCommands.WorktreeAdd(branch, path, @base));

    public GitResult RemoveWorktree(string repo, string path, bool force) =>
        Run(repo, GitCommands.WorktreeRemove(path, force));

    private GitResult Run(string folder, IReadOnlyList<string> arguments)
    {
        if (!GitCommands.IsAllowed(arguments))
        {
            throw new InvalidOperationException($"Nicht erlaubter Aufruf von git: {string.Join(' ', arguments)}");
        }

        if (!Directory.Exists(folder))
        {
            return new GitResult(-1, string.Empty, $"Ordner fehlt: {folder}");
        }

        var start = new ProcessStartInfo
        {
            FileName = _program,
            WorkingDirectory = folder,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        // Nie nach Zugangsdaten fragen, Meldungen in einer festen Sprache, und beim Lesen keine Sperre im
        // Repo anlegen, die eine CLI in der Sitzung stören könnte.
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        start.Environment["GIT_OPTIONAL_LOCKS"] = "0";
        start.Environment["LC_ALL"] = "C";

        try
        {
            using var process = Process.Start(start);
            if (process is null)
            {
                return new GitResult(-1, string.Empty, "git ließ sich nicht starten.");
            }

            process.StandardInput.Close();
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(Limit))
            {
                process.Kill(entireProcessTree: true);
                return new GitResult(-1, string.Empty, $"git hat nach {Limit.TotalSeconds:0} Sekunden nicht geantwortet.");
            }

            Task.WaitAll([output, error], Limit);
            return new GitResult(process.ExitCode, output.Result, error.Result);
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException or AggregateException)
        {
            return new GitResult(-1, string.Empty, "git fehlt oder ließ sich nicht starten.");
        }
    }
}

/// <summary>Liest, was git schreibt. Ohne Ein- und Ausgabe, damit es sich ohne Repo prüfen lässt.</summary>
public static class GitOutput
{
    private const string HeadsPrefix = "refs/heads/";

    /// <summary>
    /// <c>git worktree list --porcelain -z</c>: Felder enden mit NUL, Einträge mit einem leeren Feld. Nackte
    /// Repos und Einträge ohne Pfad fallen weg.
    /// </summary>
    public static IReadOnlyList<GitWorktree> ParseWorktrees(string output)
    {
        var worktrees = new List<GitWorktree>();
        string? path = null;
        string? head = null;
        string? branch = null;
        var bare = false;

        void Flush()
        {
            if (path is not null && !bare)
            {
                worktrees.Add(new GitWorktree(path, head, branch));
            }

            path = null;
            head = null;
            branch = null;
            bare = false;
        }

        foreach (var field in output.Split('\0'))
        {
            if (field.Length == 0)
            {
                Flush();
            }
            else if (field.StartsWith("worktree ", StringComparison.Ordinal))
            {
                path = field["worktree ".Length..];
            }
            else if (field.StartsWith("HEAD ", StringComparison.Ordinal))
            {
                var sha = field["HEAD ".Length..];
                head = sha.Length > 7 ? sha[..7] : sha;
            }
            else if (field.StartsWith("branch ", StringComparison.Ordinal))
            {
                var name = field["branch ".Length..];
                branch = name.StartsWith(HeadsPrefix, StringComparison.Ordinal) ? name[HeadsPrefix.Length..] : name;
            }
            else if (field == "bare")
            {
                bare = true;
            }
        }

        Flush();
        return worktrees;
    }

    /// <summary><c>git status --porcelain</c>: je Zeile zwei Zeichen Stand, ein Leerzeichen, der Pfad.</summary>
    public static IReadOnlyList<string> ParseStatus(string output) =>
        [.. output.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.TrimEnd('\r'))
            .Where(line => line.Length > 3)
            .Select(line => line[3..])];
}
