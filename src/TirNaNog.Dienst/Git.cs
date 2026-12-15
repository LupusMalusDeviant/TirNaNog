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

    /// <summary>
    /// git hat in der Frist keine Antwort gegeben: es lief noch, oder seine Ausgabe war nicht zu Ende gelesen.
    /// Über den Ordner sagt das nichts – anders als ein git, das fehlt, oder eines, das „kein Repo" sagt.
    /// </summary>
    public bool TimedOut { get; init; }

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

    private readonly OutputDrain _drain = new(SystemHost.LeftoverLimit);
    private readonly string _program;
    private readonly TimeSpan _limit;

    /// <param name="program">Name oder Pfad von git; gesucht wird wie in der Shell.</param>
    /// <param name="limit">Die Frist, wenn sie nicht <see cref="Limit"/> sein soll.</param>
    public Git(string program = "git", TimeSpan? limit = null)
    {
        _program = program;
        _limit = limit ?? Limit;
    }

    /// <summary>
    /// Wie viele Leseaufträge noch an den Fäden hängen, die der Dienst für alles andere braucht. Zwischen zwei
    /// Aufrufen sind es null, auch wenn ein Kind von git dessen Ausgabe noch offen hält (Vertrag 0004, N48).
    /// </summary>
    public int OpenReads => _drain.Pending;

    /// <summary>Wie viele Leitungen gerade abseits weitergelesen werden, weil ein Kind von git sie offen hält.</summary>
    public int LeftoverReads => _drain.Reads;

    /// <summary>
    /// Der Git-Stand des Ordners – null, wenn er kein Arbeitsbaum ist, git fehlt oder git nicht antwortet –,
    /// und ob git geantwortet hat. Der Stand entsteht aus vier Aufrufen; antwortet
    /// einer davon in der Frist nicht, gibt es keinen Stand – auch keinen halben, der etwa „sauber" sagte, weil
    /// die Frage nach den Änderungen ohne Antwort blieb –, und die übrigen Aufrufe entfallen (Vertrag 0004, N49).
    /// </summary>
    /// <param name="answered">
    /// false: git hat nicht geantwortet, und null heißt dann nicht „kein Repo". Ein git, das fehlt, und ein
    /// Ordner, der kein Arbeitsbaum ist, sind Antworten.
    /// </param>
    public ProjectGit? Info(string folder, out bool answered)
    {
        answered = false;
        var inside = Run(folder, GitCommands.InsideWorkTree);
        if (inside.TimedOut)
        {
            return null;
        }

        if (!IsInside(inside))
        {
            answered = true;
            return null;
        }

        var head = Run(folder, GitCommands.Head);
        if (head.TimedOut)
        {
            return null;
        }

        var branch = Run(folder, GitCommands.CurrentBranch);
        if (branch.TimedOut)
        {
            return null;
        }

        // Endet die Frage nach den Änderungen mit einem Fehler – ein beschädigter Index etwa –, weiß niemand,
        // ob der Ordner sauber ist. Für den Stand ist das wie keine Antwort (Vertrag 0004, N50 c).
        var status = Run(folder, GitCommands.Status);
        if (status.TimedOut || !status.Ok)
        {
            return null;
        }

        answered = true;
        return new ProjectGit(
            branch.Ok && branch.Output.Trim() is { Length: > 0 } name ? name : null,
            head.Ok && head.Output.Trim() is { Length: > 0 } sha ? sha : null,
            status.Output.Trim().Length > 0);
    }

    /// <param name="answered">false: git hat nicht geantwortet, und das Nein heißt dann nicht „kein Repo" (Vertrag 0004, N54).</param>
    public bool IsWorkTree(string folder, out bool answered)
    {
        var inside = Run(folder, GitCommands.InsideWorkTree);
        answered = !inside.TimedOut;
        return IsInside(inside);
    }

    /// <summary>Alle Worktrees des Repos, der Hauptordner zuerst; null, wenn git die Liste nicht liefert.</summary>
    /// <param name="answered">false: git hat nicht geantwortet; ein git, das mit einem Fehler endet, hat geantwortet.</param>
    public IReadOnlyList<GitWorktree>? Worktrees(string folder, out bool answered)
    {
        var list = Run(folder, GitCommands.WorktreeList);
        answered = !list.TimedOut;
        return list.Ok ? GitOutput.ParseWorktrees(list.Output) : null;
    }

    /// <summary>
    /// Die geänderten und neuen Dateien des Arbeitsbaums; leer heißt sauber. Null heißt: es ließ sich nicht
    /// feststellen, weil git nicht geantwortet hat oder mit einem Fehler endete – „sauber" ist das nicht
    /// (Vertrag 0004, N50).
    /// </summary>
    /// <param name="failure">Was git dazu gesagt hat, wenn es keine Liste gibt; sonst null.</param>
    public IReadOnlyList<string>? Changes(string folder, out string? failure)
    {
        var status = Run(folder, GitCommands.Status);
        failure = status.Ok ? null : status.Message;
        return status.Ok ? GitOutput.ParseStatus(status.Output) : null;
    }

    public GitResult AddWorktree(string repo, string path, string branch, string? @base) =>
        Run(repo, GitCommands.WorktreeAdd(branch, path, @base), changing: true);

    public GitResult RemoveWorktree(string repo, string path, bool force) =>
        Run(repo, GitCommands.WorktreeRemove(path, force), changing: true);

    private static bool IsInside(GitResult inside) => inside.Ok && inside.Output.Trim() == "true";

    /// <param name="changing">Der Aufruf ändert etwas; was daraus wurde, sagt sein Exitcode, nicht seine Ausgabe.</param>
    private GitResult Run(string folder, IReadOnlyList<string> arguments, bool changing = false)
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

            // Mit dem Ende des Aufrufs hört sein Lesen auf; was ein Kind von git noch offen hält, liest der
            // Abfluss abseits weiter (Vertrag 0004, N48).
            using var reads = _drain.Follow(process.StandardOutput, process.StandardError);
            if (!process.WaitForExit(_limit))
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (Exception e) when (e is Win32Exception or InvalidOperationException or NotSupportedException or AggregateException)
                {
                    // Das Beenden ist gescheitert, ganz oder für einen Teil des Baums. Abgelaufen ist die Frist
                    // trotzdem: geantwortet hat git nicht, und so wird es gemeldet (Vertrag 0004, N49).
                }

                return new GitResult(-1, string.Empty, $"git hat nach {_limit.TotalSeconds:0.#} Sekunden nicht geantwortet.")
                {
                    TimedOut = true,
                };
            }

            // git ist zu Ende, seine Ausgabe nicht unbedingt: ein Kind, das es zurücklässt – ein Hook etwa, der
            // etwas im Hintergrund startet –, erbt sie und hält sie offen. Auf sie wartet der Dienst noch
            // einmal so lange und dann nicht mehr.
            if (!reads.Wait(_limit))
            {
                // Eine Ausgabe, die nicht zu Ende gelesen ist, deutet der Dienst nicht. Ob ein Worktree
                // angelegt oder entfernt ist, sagt aber der Exitcode: der bleibt.
                var code = process.ExitCode;
                var seconds = $"{_limit.TotalSeconds:0.#}";
                return changing
                    ? new GitResult(
                        code,
                        string.Empty,
                        code == 0 ? string.Empty : $"git endete mit Exitcode {code}; seine Meldung dazu war nach {seconds} Sekunden nicht zu Ende gelesen.")
                    : new GitResult(-1, string.Empty, $"Die Ausgabe von git war nach {seconds} Sekunden nicht zu Ende gelesen.")
                    {
                        TimedOut = true,
                    };
            }

            return new GitResult(process.ExitCode, reads.Output, reads.Error);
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
