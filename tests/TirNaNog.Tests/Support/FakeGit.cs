using TirNaNog.Dienst;

namespace TirNaNog.Tests.Support;

/// <summary>
/// Ein Skript an der Stelle von git, für Tests, in denen git schweigen oder scheitern soll. Es schreibt jeden
/// Aufruf in eine Datei und antwortet wie ein Repo auf dem Zweig aus <c>zweig.txt</c> mit einer ungesicherten
/// Änderung – es sei denn, daneben liegt eine der Dateien <c>stumm</c> (kein Aufruf antwortet), <c>langsam</c>
/// mit dem zweiten Wort eines Aufrufs dahinter (dieser Aufruf antwortet erst nach zwei Sekunden), <c>stumm</c>
/// mit dem zweiten Wort eines Aufrufs dahinter (nur dieser Aufruf antwortet nicht), <c>fehler</c> mit dem
/// zweiten Wort dahinter (dieser Aufruf endet mit einem Fehler), <c>sauber</c> (es gibt keine ungesicherte
/// Änderung) oder <c>keinrepo</c> (git sagt, der Ordner sei kein Repo). Für Worktrees: <c>worktree list</c> gibt aus, was der Test hinterlegt hat,
/// <c>worktree add</c> legt den Ordner an, <c>worktree remove</c> tut nichts und gelingt.
/// </summary>
public sealed class FakeGit : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("tirnanog-git-attrappe-").FullName;

    public FakeGit()
    {
        Branch("main");
        Worktrees();
        if (OperatingSystem.IsWindows())
        {
            Program = Path.Combine(_folder, "git.cmd");
            File.WriteAllLines(Program,
            [
                "@echo off",
                "setlocal",
                "set d=%~dp0",
                "echo %*>>\"%d%rufe.txt\"",
                "if exist \"%d%langsam%2\" ping -n 3 127.0.0.1 >nul",
                "if exist \"%d%stumm\" goto haengt",
                "if exist \"%d%stumm%2\" goto haengt",
                "if exist \"%d%fehler%2\" (echo fatal: index file corrupt 1>&2& exit /b 128)",
                "if \"%1\"==\"worktree\" goto worktree",
                "if \"%1\"==\"rev-parse\" if \"%2\"==\"--is-inside-work-tree\" goto drin",
                "if \"%1\"==\"rev-parse\" echo abc1234& exit /b 0",
                "if \"%1\"==\"branch\" type \"%d%zweig.txt\"& exit /b 0",
                "if \"%1\"==\"status\" if exist \"%d%sauber\" exit /b 0",
                "if \"%1\"==\"status\" echo  M datei.txt& exit /b 0",
                "exit /b 1",
                ":drin",
                "if exist \"%d%keinrepo\" (echo fatal: not a git repository 1>&2& exit /b 128)",
                "echo true",
                "exit /b 0",
                ":worktree",
                "if \"%2\"==\"list\" type \"%d%worktrees.bin\"& exit /b 0",
                "if \"%2\"==\"add\" mkdir \"%~5\"& exit /b 0",
                "if \"%2\"==\"remove\" exit /b 0",
                "exit /b 1",
                ":haengt",
                "ping -n 30 127.0.0.1 >nul",
                "exit /b 0",
            ]);
            return;
        }

        Program = Path.Combine(_folder, "git");
        Executable.Write(Program, string.Join('\n',
        [
            "#!/bin/sh",
            "d=$(dirname \"$0\")",
            "echo \"$*\" >> \"$d/rufe.txt\"",
            "if [ -e \"$d/langsam$2\" ]; then sleep 2; fi",
            "if [ -e \"$d/stumm\" ] || [ -e \"$d/stumm$2\" ]; then sleep 30; exit 0; fi",
            "if [ -e \"$d/fehler$2\" ]; then echo 'fatal: index file corrupt' >&2; exit 128; fi",
            "case \"$1 $2\" in",
            "  \"rev-parse --is-inside-work-tree\")",
            "    if [ -e \"$d/keinrepo\" ]; then echo 'fatal: not a git repository' >&2; exit 128; fi",
            "    echo true;;",
            "  \"rev-parse --short\") echo abc1234;;",
            "  \"branch --show-current\") cat \"$d/zweig.txt\";;",
            "  \"status --porcelain\") [ -e \"$d/sauber\" ] || echo ' M datei.txt';;",
            "  \"worktree list\") cat \"$d/worktrees.bin\";;",
            "  \"worktree add\") mkdir -p \"$5\";;",
            "  \"worktree remove\") ;;",
            "  *) exit 1;;",
            "esac",
            "exit 0",
        ]) + "\n");
    }

    /// <summary>Der Pfad des Skripts, für <see cref="Git"/>.</summary>
    public string Program { get; }

    /// <summary>Wie oft das Skript bisher aufgerufen wurde.</summary>
    public int Calls => Lines().Count;

    /// <summary>Die Aufrufe, die mit diesen Worten beginnen, etwa <c>worktree remove</c>.</summary>
    public IReadOnlyList<string> CallsOf(string start) =>
        [.. Lines().Where(line => line.StartsWith(start, StringComparison.Ordinal))];

    public void Branch(string name) => File.WriteAllText(Path.Combine(_folder, "zweig.txt"), name);

    /// <summary>Was <c>worktree list</c> ausgibt: die Ordner in dieser Reihenfolge, der Hauptordner zuerst.</summary>
    public void Worktrees(params string[] paths)
    {
        var head = new string('a', 40);
        var entries = paths.Select((path, index) =>
            $"worktree {path}\0HEAD {head}\0branch refs/heads/{(index == 0 ? "main" : "tnn/" + Path.GetFileName(path))}\0\0");
        File.WriteAllText(Path.Combine(_folder, "worktrees.bin"), string.Concat(entries));
    }

    /// <summary>Kein Aufruf antwortet mehr.</summary>
    public void Silent(bool on) => Mark("stumm", on);

    /// <summary>Nur dieser eine Aufruf antwortet nicht mehr.</summary>
    public void SilentAt(IReadOnlyList<string> command, bool on) => Mark("stumm" + command[1], on);

    /// <summary>Dieser eine Aufruf antwortet erst nach zwei Sekunden.</summary>
    public void SlowAt(IReadOnlyList<string> command, bool on) => Mark("langsam" + command[1], on);

    /// <summary>Dieser eine Aufruf endet mit einem Fehler, wie bei einem beschädigten Index.</summary>
    public void FailingAt(IReadOnlyList<string> command, bool on) => Mark("fehler" + command[1], on);

    /// <summary>Die Frage nach den Änderungen bekommt die Antwort „keine".</summary>
    public void Clean(bool on) => Mark("sauber", on);

    public void NoRepository(bool on) => Mark("keinrepo", on);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Ein Wegwerfordner, der sich nicht löschen lässt, ist kein Fehler des Tests.
        }
    }

    private List<string> Lines()
    {
        try
        {
            var file = Path.Combine(_folder, "rufe.txt");
            return File.Exists(file) ? [.. File.ReadAllLines(file)] : [];
        }
        catch (IOException)
        {
            // Das Skript schreibt gerade; beim nächsten Blick ist die Zeile da.
            return [];
        }
    }

    private void Mark(string name, bool on)
    {
        var file = Path.Combine(_folder, name);
        if (on)
        {
            File.WriteAllText(file, string.Empty);
        }
        else
        {
            File.Delete(file);
        }
    }
}
