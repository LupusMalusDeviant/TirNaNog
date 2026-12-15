using TirNaNog.Dienst;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für den Zugriff auf git (Vertrag 0004, Regeln 3 und 7 bis 9): welche Aufrufe erlaubt sind, wie
/// die Ausgabe gelesen wird, und gegen ein Wegwerf-Repo, was das echte git daraus macht.
/// </summary>
public sealed class GitTests
{
    private static readonly string Folder = OperatingSystem.IsWindows() ? @"X:\Code\Hub.worktrees\a" : "/code/hub.worktrees/a";

    [Fact]
    public void The_calls_the_service_makes_are_allowed()
    {
        GitCommands.IsAllowed(GitCommands.InsideWorkTree).ShouldBeTrue();
        GitCommands.IsAllowed(GitCommands.Head).ShouldBeTrue();
        GitCommands.IsAllowed(GitCommands.CurrentBranch).ShouldBeTrue();
        GitCommands.IsAllowed(GitCommands.Status).ShouldBeTrue();
        GitCommands.IsAllowed(GitCommands.WorktreeList).ShouldBeTrue();
        GitCommands.IsAllowed(GitCommands.WorktreeAdd("tnn/a", Folder, null)).ShouldBeTrue();
        GitCommands.IsAllowed(GitCommands.WorktreeAdd("tnn/a", Folder, "main")).ShouldBeTrue();
        GitCommands.IsAllowed(GitCommands.WorktreeRemove(Folder, force: false)).ShouldBeTrue();
        GitCommands.IsAllowed(GitCommands.WorktreeRemove(Folder, force: true)).ShouldBeTrue();
    }

    [Theory]
    [InlineData("commit", "-m", "x")]
    [InlineData("push")]
    [InlineData("push", "--force")]
    [InlineData("merge", "main")]
    [InlineData("reset", "--hard")]
    [InlineData("clean", "-fd")]
    [InlineData("branch", "-D", "tnn/a")]
    [InlineData("branch", "--show-current", "-D", "tnn/a")]
    [InlineData("checkout", "main")]
    [InlineData("worktree", "prune")]
    [InlineData("status")]
    [InlineData("status", "--porcelain", "--ignored")]
    [InlineData("rev-parse", "HEAD")]
    [InlineData("-c", "core.hooksPath=x", "status", "--porcelain")]
    [InlineData]
    public void Everything_else_is_refused_before_a_process_starts(params string[] arguments)
    {
        GitCommands.IsAllowed(arguments).ShouldBeFalse();
    }

    [Fact]
    public void A_worktree_only_gets_a_branch_under_the_prefix_of_the_hub()
    {
        GitCommands.IsAllowed(["worktree", "add", "-b", "main", Folder]).ShouldBeFalse();
        GitCommands.IsAllowed(["worktree", "add", "-b", "tnn/", Folder]).ShouldBeFalse();
        GitCommands.IsAllowed(["worktree", "add", "-b", "tnn/Gross", Folder]).ShouldBeFalse();
        GitCommands.IsAllowed(["worktree", "add", "-b", "tnn/a b", Folder]).ShouldBeFalse();
    }

    [Fact]
    public void A_path_or_a_base_that_reads_as_a_switch_is_refused()
    {
        GitCommands.IsAllowed(["worktree", "add", "-b", "tnn/a", "--force"]).ShouldBeFalse();
        GitCommands.IsAllowed(["worktree", "add", "-b", "tnn/a", "relativ"]).ShouldBeFalse();
        GitCommands.IsAllowed(["worktree", "add", "-b", "tnn/a", Folder, "--detach"]).ShouldBeFalse();
        GitCommands.IsAllowed(["worktree", "remove", "--force", "--force"]).ShouldBeFalse();
        GitCommands.IsAllowed(["worktree", "remove", "relativ"]).ShouldBeFalse();
    }

    [Fact]
    public void The_list_of_worktrees_is_read_field_by_field()
    {
        var output = string.Join('\0',
            "worktree X:/Code/Hub", "HEAD 2ee09f6aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "branch refs/heads/main", string.Empty,
            "worktree X:/Code/Hub.worktrees/a", "HEAD 7dc9aefbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb", "branch refs/heads/tnn/a", string.Empty,
            "worktree X:/Code/Hub.worktrees/lose", "HEAD 9cee88ecccccccccccccccccccccccccccccccc", "detached", string.Empty,
            string.Empty);

        var worktrees = GitOutput.ParseWorktrees(output);

        worktrees.ShouldBe(
        [
            new GitWorktree("X:/Code/Hub", "2ee09f6", "main"),
            new GitWorktree("X:/Code/Hub.worktrees/a", "7dc9aef", "tnn/a"),
            new GitWorktree("X:/Code/Hub.worktrees/lose", "9cee88e", null),
        ]);
    }

    [Fact]
    public void A_bare_repository_is_no_worktree_and_an_empty_list_stays_empty()
    {
        GitOutput.ParseWorktrees("worktree X:/Code/Hub.git\0bare\0\0").ShouldBeEmpty();
        GitOutput.ParseWorktrees(string.Empty).ShouldBeEmpty();
    }

    [Fact]
    public void The_status_names_every_changed_and_new_file()
    {
        GitOutput.ParseStatus(" M src/a.cs\r\n?? neu.txt\nA  b/c.md\n").ShouldBe(["src/a.cs", "neu.txt", "b/c.md"]);
        GitOutput.ParseStatus(string.Empty).ShouldBeEmpty();
    }

    [Fact]
    public void A_folder_outside_of_any_repository_has_no_git_state()
    {
        TempRepo.Require();
        var folder = Directory.CreateTempSubdirectory("tirnanog-kein-repo-").FullName;
        try
        {
            var git = new Git();

            git.IsWorkTree(folder, out _).ShouldBeFalse();
            git.Info(folder, out _).ShouldBeNull();
            git.Worktrees(folder, out _).ShouldBeNull();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void A_missing_folder_and_a_missing_git_are_answers_and_no_errors()
    {
        new Git().Info(Path.Combine(Path.GetTempPath(), "tirnanog-gibt-es-nicht"), out _).ShouldBeNull();

        var folder = Directory.CreateTempSubdirectory("tirnanog-ohne-git-").FullName;
        try
        {
            var missing = new Git("git-das-es-nicht-gibt");

            missing.IsWorkTree(folder, out _).ShouldBeFalse();
            missing.Info(folder, out _).ShouldBeNull();
            missing.AddWorktree(folder, Folder, "tnn/a", null).Ok.ShouldBeFalse();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void A_repository_reports_branch_head_and_whether_something_is_unsaved()
    {
        TempRepo.Require();
        using var repo = new TempRepo();
        var git = new Git();

        var clean = git.Info(repo.Path, out _);
        File.WriteAllText(Path.Combine(repo.Path, "neu.txt"), "x");
        var dirty = git.Info(repo.Path, out _);

        clean.ShouldNotBeNull();
        clean.Branch.ShouldBe("main");
        clean.Head.ShouldBe(repo.Git("rev-parse", "--short", "HEAD").Trim());
        clean.Dirty.ShouldBeFalse();
        dirty!.Dirty.ShouldBeTrue();
        git.Changes(repo.Path, out _).ShouldBe(["neu.txt"]);
    }

    [Fact]
    public void A_repository_without_a_commit_has_a_branch_and_no_head()
    {
        TempRepo.Require();
        var folder = Directory.CreateTempSubdirectory("tirnanog-leer-").FullName;
        try
        {
            TempRepo.Run(folder, "init", "-q", "-b", "main");

            var info = new Git().Info(folder, out _);

            info.ShouldNotBeNull();
            info.Branch.ShouldBe("main");
            info.Head.ShouldBeNull();
        }
        finally
        {
            foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void A_worktree_is_added_on_a_new_branch_listed_and_removed_and_the_branch_stays()
    {
        TempRepo.Require();
        using var repo = new TempRepo();
        var git = new Git();
        var path = Path.Combine(repo.Root, "projekt.worktrees", "a");

        var added = git.AddWorktree(repo.Path, path, "tnn/a", null);
        var listed = git.Worktrees(repo.Path, out _);
        var removed = git.RemoveWorktree(repo.Path, path, force: false);

        added.Ok.ShouldBeTrue(added.Message);
        listed.ShouldNotBeNull();
        listed.Count.ShouldBe(2);
        Core.ProjectRules.SamePath(listed[0].Path, repo.Path).ShouldBeTrue(listed[0].Path);
        listed[0].Branch.ShouldBe("main");
        Core.ProjectRules.SamePath(listed[1].Path, path).ShouldBeTrue(listed[1].Path);
        listed[1].Branch.ShouldBe("tnn/a");
        removed.Ok.ShouldBeTrue(removed.Message);
        Directory.Exists(path).ShouldBeFalse();
        repo.Git("branch", "--list", "tnn/a").ShouldContain("tnn/a");
    }

    [Fact]
    public void An_existing_branch_is_never_overwritten()
    {
        TempRepo.Require();
        using var repo = new TempRepo();
        repo.Git("branch", "tnn/a");

        var added = new Git().AddWorktree(repo.Path, Path.Combine(repo.Root, "projekt.worktrees", "a"), "tnn/a", null);

        added.Ok.ShouldBeFalse();
        added.Message.ShouldContain("tnn/a");
    }

    [Fact]
    public void A_worktree_with_unsaved_changes_is_only_removed_with_force()
    {
        TempRepo.Require();
        using var repo = new TempRepo();
        var git = new Git();
        var path = Path.Combine(repo.Root, "projekt.worktrees", "a");
        git.AddWorktree(repo.Path, path, "tnn/a", "main").Ok.ShouldBeTrue();
        File.WriteAllText(Path.Combine(path, "neu.txt"), "x");

        var refused = git.RemoveWorktree(repo.Path, path, force: false);
        var stillThere = Directory.Exists(path);
        var forced = git.RemoveWorktree(repo.Path, path, force: true);

        refused.Ok.ShouldBeFalse();
        stillThere.ShouldBeTrue();
        forced.Ok.ShouldBeTrue(forced.Message);
        Directory.Exists(path).ShouldBeFalse();
    }
}
