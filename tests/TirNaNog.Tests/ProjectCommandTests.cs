using System.Text.Json;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für die Befehle zu Projekten gegen Vertrag 0004: <c>project ls|add|rm</c> und <c>new</c> mit
/// Projekt und Worktree. Der Dienst läuft mit Attrappen, git ist das echte.
/// </summary>
public sealed class ProjectCommandTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public void The_help_names_the_project_commands()
    {
        Cli.Usage.ShouldContain("tirnanog project ls | add <ordner>");
        Cli.Usage.ShouldContain("--project <id> [--worktree [<name>]]");
    }

    [Theory]
    [InlineData("project")]
    [InlineData("project", "gibts-nicht")]
    [InlineData("project", "ls", "zu-viel")]
    [InlineData("project", "ls", "--name", "x")]
    [InlineData("project", "add")]
    [InlineData("project", "rm")]
    [InlineData("project", "rm", "a", "b")]
    [InlineData("project", "add", "ordner", "--unbekannt")]
    [InlineData("new", "--profile", "signal-abo", "--worktree")]
    [InlineData("new", "--profile", "signal-abo", "--project", "p", "--worktree", "--cwd", "x")]
    public async Task Wrong_calls_exit_with_usage_and_reach_no_service(params string[] args)
    {
        var (code, output, error) = await CliRunner.RunAsync(CliRunner.HostWithoutService(), args);

        code.ShouldBe(ExitCode.Usage);
        output.ShouldBeEmpty();
        error.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task Without_projects_ls_says_so()
    {
        await using var hub = new HubFixture();

        var (code, output, _) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "project", "ls");

        code.ShouldBe(ExitCode.Ok);
        output.Trim().ShouldBe("Keine Projekte.");
    }

    [Fact]
    public async Task Add_takes_a_folder_relative_to_the_caller_and_ls_shows_it()
    {
        await using var hub = new HubFixture();
        Directory.CreateDirectory(Path.Combine(hub.DataDir, "Mein Projekt"));
        var host = CliRunner.HostFor(hub);

        var added = await CliRunner.RunAsync(host, "project", "add", "Mein Projekt");
        var listed = await CliRunner.RunAsync(host, "project", "ls");

        added.Code.ShouldBe(ExitCode.Ok);
        added.Out.Trim().ShouldBe("mein-projekt");
        listed.Out.ShouldContain("PROJEKT");
        listed.Out.ShouldContain("mein-projekt");
        listed.Out.ShouldContain(Path.Combine(hub.DataDir, "Mein Projekt"));
    }

    [Fact]
    public async Task Add_with_a_name_uses_it_for_the_id_and_json_gives_the_raw_answer()
    {
        await using var hub = new HubFixture();

        var (code, output, _) = await CliRunner.RunAsync(
            CliRunner.HostFor(hub), "project", "add", ".", "--name", "Schaltpult", "--json");

        code.ShouldBe(ExitCode.Ok);
        using var project = JsonDocument.Parse(output);
        project.RootElement.GetProperty("id").GetString().ShouldBe("schaltpult");
        project.RootElement.GetProperty("name").GetString().ShouldBe("Schaltpult");
        project.RootElement.GetProperty("path").GetString().ShouldBe(hub.DataDir);
    }

    [Fact]
    public async Task Adding_a_missing_folder_fails_with_the_reason()
    {
        await using var hub = new HubFixture();

        var (code, output, error) = await CliRunner.RunAsync(CliRunner.HostFor(hub), "project", "add", "gibt-es-nicht");

        code.ShouldBe(ExitCode.Failed);
        output.ShouldBeEmpty();
        error.ShouldContain("Ordner fehlt");
    }

    [Fact]
    public async Task Rm_takes_the_project_from_the_list_and_leaves_the_folder()
    {
        await using var hub = new HubFixture();
        var host = CliRunner.HostFor(hub);
        await CliRunner.RunAsync(host, "project", "add", ".", "--name", "weg");

        var removed = await CliRunner.RunAsync(host, "project", "rm", "weg");
        var listed = await CliRunner.RunAsync(host, "project", "ls");
        var again = await CliRunner.RunAsync(host, "project", "rm", "weg");

        removed.Code.ShouldBe(ExitCode.Ok);
        removed.Out.ShouldContain("Ordner, Worktrees und Sitzungen bleiben");
        listed.Out.Trim().ShouldBe("Keine Projekte.");
        Directory.Exists(hub.DataDir).ShouldBeTrue();
        again.Code.ShouldBe(ExitCode.Failed);
        again.Err.ShouldContain("Projekt unbekannt");
    }

    [Fact]
    public async Task Ls_shows_branch_and_unsaved_changes_of_a_git_project()
    {
        TempRepo.Require();
        await using var hub = new HubFixture();
        using var repo = new TempRepo();
        var host = CliRunner.HostFor(hub);
        await CliRunner.RunAsync(host, "project", "add", repo.Path);
        File.WriteAllText(Path.Combine(repo.Path, "neu.txt"), "x");

        // Der Stand wird beim Hinzufügen gelesen; eine Sitzung im Projekt lässt ihn neu lesen.
        var client = await hub.ConnectAsync();
        await client.CreateSessionAsync(new("signal-abo", string.Empty, 80, 24, ProjectId: "projekt"), Cancel);

        // Gelesen wird im Hintergrund, vom Takt des Dienstes oder von diesem Aufruf; gewartet wird auf das Ergebnis.
        var output = string.Empty;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(HubFixture.Limit);
        while (!output.Contains("main *", StringComparison.Ordinal))
        {
            await hub.Hub.Projects.Tick(clientConnected: true);
            (_, output, _) = await CliRunner.RunAsync(host, "project", "ls");
            await Task.Delay(25, timeout.Token);
        }

        output.ShouldContain("1");
    }

    /// <summary>
    /// Hier steht ein Skript an der Stelle von git, das an der Frage nach den Änderungen scheitert: das gilt
    /// wie keine Antwort (Vertrag 0004, N50 c), und das Projekt sagt es (N53 f).
    /// </summary>
    [Fact]
    public async Task Ls_marks_a_project_whose_git_did_not_answer_with_a_question_mark()
    {
        using var fake = new FakeGit();
        await using var hub = new HubFixture(git: new TirNaNog.Dienst.Git(fake.Program, Limits.Answer));
        var host = CliRunner.HostFor(hub);
        await CliRunner.RunAsync(host, "project", "add", Directory.CreateDirectory(Path.Combine(hub.DataDir, "bekannt")).FullName);
        var (_, before, _) = await CliRunner.RunAsync(host, "project", "ls");

        fake.FailingAt(TirNaNog.Dienst.GitCommands.Status, true);
        await CliRunner.RunAsync(host, "project", "add", Directory.CreateDirectory(Path.Combine(hub.DataDir, "nie")).FullName);
        var output = string.Empty;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(Limits.Answer);
        while (!output.Contains("main * ?", StringComparison.Ordinal))
        {
            hub.Time.Advance(TimeSpan.FromSeconds(31));
            await hub.Hub.Projects.Tick(clientConnected: true);
            (_, output, _) = await CliRunner.RunAsync(host, "project", "ls");
            await Task.Delay(25, timeout.Token);
        }

        // Vorher: der Zweig mit dem Stern, ohne Fragezeichen.
        Row(before, "bekannt")[1..3].ShouldBe(["main", "*"]);
        Row(before, "bekannt")[3].ShouldNotBe("?");

        // Der zuletzt gelesene Stand, mit Fragezeichen; und wo es noch keinen gab, nur das Fragezeichen.
        Row(output, "bekannt")[1..4].ShouldBe(["main", "*", "?"]);
        Row(output, "nie")[1].ShouldBe("?");
    }

    /// <summary>Ein älterer Dienst nennt das Feld nicht; dann hat git geantwortet (Vertrag 0004, N53 e).</summary>
    [Theory]
    [InlineData("""{"git":{"branch":"main","head":"abc1234","dirty":true}}""", "main *")]
    [InlineData("""{"git":null}""", "-")]
    [InlineData("""{"git":{"branch":"main","head":"abc1234","dirty":false},"gitUnanswered":false}""", "main")]
    [InlineData("""{"git":{"branch":null,"head":"abc1234","dirty":false},"gitUnanswered":true}""", "abc1234 ?")]
    public void The_branch_column_reads_a_project_with_and_without_the_field(string project, string shown)
    {
        using var json = JsonDocument.Parse(project);

        TirNaNog.Commands.Project.Branch(json.RootElement).ShouldBe(shown);
    }

    /// <summary>Die Wörter der Zeile eines Projekts in der Ausgabe von <c>project ls</c>.</summary>
    private static string[] Row(string output, string projectId) =>
        output.Split('\n')
            .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Single(words => words.Length > 0 && words[0] == projectId);

    [Fact]
    public async Task New_with_a_project_starts_in_the_folder_of_the_project()
    {
        await using var hub = new HubFixture();
        var folder = Directory.CreateDirectory(Path.Combine(hub.DataDir, "arbeit")).FullName;
        var host = CliRunner.HostFor(hub);
        await CliRunner.RunAsync(host, "project", "add", folder);

        var (code, output, _) = await CliRunner.RunAsync(host, "new", "--profile", "signal-abo", "--project", "arbeit");

        code.ShouldBe(ExitCode.Ok);
        var client = await hub.ConnectAsync();
        var session = await client.GetSessionAsync(output.Trim(), Cancel);
        session.Cwd.ShouldBe(folder);
        session.ProjectId.ShouldBe("arbeit");
        session.Worktree.ShouldBeNull();
    }

    [Fact]
    public async Task New_with_worktree_and_a_name_starts_in_a_new_worktree_next_to_the_project()
    {
        TempRepo.Require();
        await using var hub = new HubFixture();
        using var repo = new TempRepo();
        var host = CliRunner.HostFor(hub);
        await CliRunner.RunAsync(host, "project", "add", repo.Path);

        var (code, output, error) = await CliRunner.RunAsync(
            host, "new", "--profile", "signal-abo", "--project", "projekt", "--worktree", "Profil-Pflege", "--json");

        code.ShouldBe(ExitCode.Ok, error);
        using var session = JsonDocument.Parse(output);
        var expected = Path.Combine(repo.Path + ".worktrees", "profil-pflege");
        session.RootElement.GetProperty("worktree").GetString().ShouldBe(expected);
        session.RootElement.GetProperty("cwd").GetString().ShouldBe(expected);
        repo.Git("branch", "--list", "tnn/profil-pflege").ShouldContain("tnn/profil-pflege");
    }

    [Fact]
    public async Task New_with_worktree_and_no_name_takes_the_title()
    {
        TempRepo.Require();
        await using var hub = new HubFixture();
        using var repo = new TempRepo();
        var host = CliRunner.HostFor(hub);
        await CliRunner.RunAsync(host, "project", "add", repo.Path);

        var (code, output, error) = await CliRunner.RunAsync(
            host, "new", "--profile", "signal-abo", "--project", "projekt", "--worktree", "--title", "Quellen anzeigen", "--json");

        code.ShouldBe(ExitCode.Ok, error);
        using var session = JsonDocument.Parse(output);
        session.RootElement.GetProperty("worktree").GetString()
            .ShouldBe(Path.Combine(repo.Path + ".worktrees", "quellen-anzeigen"));
    }

    /// <summary>
    /// Hier steht ein Skript an der Stelle von git, das auf die Frage nach dem Arbeitsbaum nicht antwortet.
    /// Die Befehlszeile zeigt, was der Dienst dazu sagt – nicht „Kein Git-Repo" (Vertrag 0004, N54 h).
    /// </summary>
    [Fact]
    public async Task New_with_worktree_says_that_git_does_not_answer()
    {
        using var fake = new FakeGit();
        await using var hub = new HubFixture(git: new TirNaNog.Dienst.Git(fake.Program, Limits.Silence));
        var host = CliRunner.HostFor(hub);
        var folder = Directory.CreateDirectory(Path.Combine(hub.DataDir, "bekannt")).FullName;
        await CliRunner.RunAsync(host, "project", "add", folder);

        fake.SilentAt(TirNaNog.Dienst.GitCommands.InsideWorkTree, true);
        var (code, output, error) = await CliRunner.RunAsync(
            host, "new", "--profile", "signal-abo", "--project", "bekannt", "--worktree", "a");

        code.ShouldBe(ExitCode.Failed);
        output.ShouldBeEmpty();
        error.Trim().ShouldBe($"new: git antwortet nicht: {folder}");
        hub.Ptys.Started.ShouldBeEmpty();
    }
}
