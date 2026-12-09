using System.Text.Json;
using TirNaNog.Core;
using TirNaNog.Protocol;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für Projekte und Worktrees im Dienst gegen Vertrag 0004: über die echte Pipe, mit dem echten
/// Client und dem echten git in einem Wegwerf-Repo. Pseudo-Terminals sind Attrappen.
/// </summary>
public sealed class ProjectServiceTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static async Task<RpcException> FailsAsync(Func<Task> call) => await Should.ThrowAsync<RpcException>(call);

    private static string Sub(HubFixture hub, string name) => Directory.CreateDirectory(Path.Combine(hub.DataDir, name)).FullName;

    /// <summary>Wartet auf eine project.changed-Mitteilung, die die Bedingung erfüllt.</summary>
    private static async Task<Project> ProjectChangedAsync(HubFixture hub, Func<Project, bool> predicate)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(HubFixture.Limit);
        while (true)
        {
            foreach (var (method, parameters) in hub.Notifications.All)
            {
                if (method == Methods.ProjectChanged
                    && parameters?.Deserialize(ProtocolJson.Default.Project) is { } project
                    && predicate(project))
                {
                    return project;
                }
            }

            // Gelesen wird im Hintergrund: vom Takt des Dienstes oder von diesem Aufruf.
            await hub.Hub.Projects.Tick(clientConnected: true);
            await Task.Delay(20, timeout.Token);
        }
    }

    [Fact]
    public async Task A_new_service_has_no_projects()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        (await client.ListProjectsAsync(Cancel)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Adding_a_folder_makes_it_a_project_named_after_the_folder_and_tells_every_client()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var folder = Sub(hub, "Mein Projekt");

        var project = await client.AddProjectAsync(folder, null, Cancel);

        project.Id.ShouldBe("mein-projekt");
        project.Name.ShouldBe("Mein Projekt");
        project.Path.ShouldBe(folder);
        project.Exists.ShouldBeTrue();
        project.Git.ShouldBeNull();
        project.Brokkr.ShouldBeNull();
        project.WorktreeRoot.ShouldBeNull();
        project.Sessions.ShouldBe(0);
        (await client.ListProjectsAsync(Cancel)).ShouldBe([project]);
        (await ProjectChangedAsync(hub, p => p.Id == "mein-projekt")).ShouldBe(project);
    }

    [Fact]
    public async Task The_service_puts_nothing_into_the_folder_of_a_project()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var folder = Sub(hub, "leer");

        await client.AddProjectAsync(folder, null, Cancel);
        await client.ListProjectsAsync(Cancel);

        Directory.EnumerateFileSystemEntries(folder).ShouldBeEmpty();
    }

    [Fact]
    public async Task Two_projects_with_the_same_name_get_different_ids()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        var first = await client.AddProjectAsync(Sub(hub, "a"), "Hub", Cancel);
        var second = await client.AddProjectAsync(Sub(hub, "b"), "Hub", Cancel);

        first.Id.ShouldBe("hub");
        second.Id.ShouldBe("hub-2");
    }

    [Fact]
    public async Task The_same_folder_is_not_added_twice()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var folder = Sub(hub, "einmal");
        await client.AddProjectAsync(folder, null, Cancel);

        var failure = await FailsAsync(() => client.AddProjectAsync(folder + Path.DirectorySeparatorChar, "anders", Cancel));

        failure.Code.ShouldBe(ErrorCodes.UnknownProject);
        failure.Message.ShouldContain("einmal");
    }

    [Fact]
    public async Task A_missing_folder_and_a_relative_path_are_refused()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        var missing = await FailsAsync(() => client.AddProjectAsync(Path.Combine(hub.DataDir, "fehlt"), null, Cancel));
        var relative = await FailsAsync(() => client.AddProjectAsync("nur-ein-name", null, Cancel));

        missing.Code.ShouldBe(ErrorCodes.FolderMissing);
        relative.Code.ShouldBe(ErrorCodes.InvalidParams);
    }

    [Fact]
    public async Task Projects_survive_a_restart_of_the_service()
    {
        var dataDir = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        try
        {
            string folder;
            await using (var first = new HubFixture(dataDir))
            {
                var client = await first.ConnectAsync();
                folder = Sub(first, "bleibt");
                await client.AddProjectAsync(folder, "Bleibt", Cancel);
            }

            await using var second = new HubFixture(dataDir);
            var again = await second.ConnectAsync();

            var projects = await again.ListProjectsAsync(Cancel);

            projects.Count.ShouldBe(1);
            projects[0].Id.ShouldBe("bleibt");
            projects[0].Name.ShouldBe("Bleibt");
            projects[0].Path.ShouldBe(folder);
        }
        finally
        {
            try
            {
                Directory.Delete(dataDir, recursive: true);
            }
            catch (IOException)
            {
                // SQLite gibt die Datei unter Windows manchmal erst später frei.
            }
        }
    }

    [Fact]
    public async Task Update_renames_a_project_and_sets_and_resets_the_place_for_worktrees()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        await client.AddProjectAsync(Sub(hub, "p"), null, Cancel);
        var root = Sub(hub, "baeume");

        var renamed = await client.UpdateProjectAsync(new ProjectUpdateParams("p", Name: "Neuer Name"), Cancel);
        var placed = await client.UpdateProjectAsync(new ProjectUpdateParams("p", WorktreeRoot: root), Cancel);
        var reset = await client.UpdateProjectAsync(new ProjectUpdateParams("p", WorktreeRoot: string.Empty), Cancel);

        renamed.Id.ShouldBe("p");
        renamed.Name.ShouldBe("Neuer Name");
        placed.Name.ShouldBe("Neuer Name");
        placed.WorktreeRoot.ShouldBe(root);
        reset.WorktreeRoot.ShouldBeNull();
    }

    [Fact]
    public async Task An_unknown_project_is_its_own_error()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        var update = await FailsAsync(() => client.UpdateProjectAsync(new ProjectUpdateParams("fehlt", Name: "x"), Cancel));
        var remove = await FailsAsync(() => client.RemoveProjectAsync("fehlt", Cancel));
        var worktrees = await FailsAsync(() => client.ListWorktreesAsync("fehlt", Cancel));
        var session = await FailsAsync(() => client.CreateSessionAsync(
            new SessionCreateParams("signal-abo", hub.DataDir, 80, 24, ProjectId: "fehlt"), Cancel));

        update.Code.ShouldBe(ErrorCodes.UnknownProject);
        remove.Code.ShouldBe(ErrorCodes.UnknownProject);
        worktrees.Code.ShouldBe(ErrorCodes.UnknownProject);
        session.Code.ShouldBe(ErrorCodes.UnknownProject);
        hub.Ptys.Started.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_brokkr_project_is_recognised_by_its_lock_file()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var folder = Sub(hub, "geschmiedet");
        Directory.CreateDirectory(Path.Combine(folder, ".brokkr"));
        File.WriteAllText(
            Path.Combine(folder, ".brokkr", "lock.json"),
            """{ "schemaVersion": 1, "brokkr": "0.2.0", "vorlage": { "id": "dotnet-cli", "version": "0.2.0" } }""");

        var project = await client.AddProjectAsync(folder, null, Cancel);

        project.Brokkr.ShouldBe(new ProjectBrokkr("0.2.0", "dotnet-cli"));
    }

    [Fact]
    public async Task An_unreadable_lock_file_means_no_brokkr_project_and_no_error()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var folder = Sub(hub, "kaputt");
        Directory.CreateDirectory(Path.Combine(folder, ".brokkr"));
        File.WriteAllText(Path.Combine(folder, ".brokkr", "lock.json"), "{ kein json");

        var project = await client.AddProjectAsync(folder, null, Cancel);

        project.Brokkr.ShouldBeNull();
    }

    [Fact]
    public async Task A_session_started_in_a_folder_of_a_project_belongs_to_the_innermost_project()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var outer = Sub(hub, "aussen");
        var inner = Directory.CreateDirectory(Path.Combine(outer, "innen")).FullName;
        var deep = Directory.CreateDirectory(Path.Combine(inner, "src")).FullName;
        await client.AddProjectAsync(outer, null, Cancel);
        await client.AddProjectAsync(inner, null, Cancel);

        var inInner = await client.CreateSessionAsync(new SessionCreateParams("signal-abo", deep, 80, 24), Cancel);
        var inOuter = await client.CreateSessionAsync(new SessionCreateParams("signal-abo", outer, 80, 24), Cancel);
        var outside = await client.CreateSessionAsync(new SessionCreateParams("signal-abo", hub.DataDir, 80, 24), Cancel);

        inInner.ProjectId.ShouldBe("innen");
        inOuter.ProjectId.ShouldBe("aussen");
        outside.ProjectId.ShouldBeNull();
    }

    [Fact]
    public async Task A_session_with_a_project_and_no_folder_starts_in_the_folder_of_the_project()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var folder = Sub(hub, "arbeit");
        await client.AddProjectAsync(folder, null, Cancel);

        var session = await client.CreateSessionAsync(
            new SessionCreateParams("signal-abo", string.Empty, 80, 24, ProjectId: "arbeit"), Cancel);

        session.Cwd.ShouldBe(folder);
        session.ProjectId.ShouldBe("arbeit");
        hub.Ptys.Last.Start.Cwd.ShouldBe(folder);
    }

    [Fact]
    public async Task A_project_counts_its_running_sessions_and_tells_when_the_number_changes()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        await client.AddProjectAsync(Sub(hub, "zaehlt"), null, Cancel);

        var session = await client.CreateSessionAsync(
            new SessionCreateParams("signal-abo", string.Empty, 80, 24, ProjectId: "zaehlt"), Cancel);
        var counted = await ProjectChangedAsync(hub, p => p.Sessions == 1);
        hub.Ptys.Last.Exit(0);
        await hub.Notifications.WaitForSessionAsync(s => s.Id == session.Id && s.State == SessionState.Exited);
        var emptied = await ProjectChangedAsync(hub, p => p.Sessions == 0 && p.LastUsedAt == counted.LastUsedAt);

        counted.Id.ShouldBe("zaehlt");
        emptied.Id.ShouldBe("zaehlt");
        (await client.ListProjectsAsync(Cancel)).Single().Sessions.ShouldBe(0);
    }

    [Fact]
    public async Task Removing_a_project_keeps_folder_and_sessions_and_the_sessions_lose_their_project()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var folder = Sub(hub, "geht");
        await client.AddProjectAsync(folder, null, Cancel);
        var running = await client.CreateSessionAsync(
            new SessionCreateParams("signal-abo", string.Empty, 80, 24, ProjectId: "geht"), Cancel);
        var ended = await client.CreateSessionAsync(
            new SessionCreateParams("signal-abo", string.Empty, 80, 24, ProjectId: "geht"), Cancel);
        hub.Ptys.Last.Exit(0);
        await hub.Notifications.WaitForSessionAsync(s => s.Id == ended.Id && s.State == SessionState.Exited);

        await client.RemoveProjectAsync("geht", Cancel);

        (await client.ListProjectsAsync(Cancel)).ShouldBeEmpty();
        Directory.Exists(folder).ShouldBeTrue();
        (await client.GetSessionAsync(running.Id, Cancel)).ProjectId.ShouldBeNull();
        (await client.GetSessionAsync(running.Id, Cancel)).State.ShouldBe(SessionState.Starting);
        (await client.GetSessionAsync(ended.Id, Cancel)).ProjectId.ShouldBeNull();
        var notice = await hub.Notifications.WaitForAsync(Methods.ProjectRemoved);
        notice.GetProperty("projectId").GetString().ShouldBe("geht");
    }

    [Fact]
    public async Task A_folder_that_disappears_leaves_the_project_standing_as_missing()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var folder = Sub(hub, "verschwindet");
        await client.AddProjectAsync(folder, null, Cancel);
        Directory.Delete(folder);
        hub.Time.Advance(TimeSpan.FromSeconds(31));

        var missing = await ProjectChangedAsync(hub, p => !p.Exists);
        var failure = await FailsAsync(() => client.CreateSessionAsync(
            new SessionCreateParams("signal-abo", string.Empty, 80, 24, ProjectId: "verschwindet"), Cancel));

        missing.Id.ShouldBe("verschwindet");
        failure.Code.ShouldBe(ErrorCodes.FolderMissing);
    }

    [Fact]
    public async Task A_git_project_reports_branch_head_and_unsaved_changes()
    {
        TempRepo.Require();
        await using var hub = new HubFixture();
        using var repo = new TempRepo();
        var client = await hub.ConnectAsync();

        var project = await client.AddProjectAsync(repo.Path, null, Cancel);
        File.WriteAllText(Path.Combine(repo.Path, "neu.txt"), "x");
        hub.Time.Advance(TimeSpan.FromSeconds(31));
        var dirty = await ProjectChangedAsync(hub, p => p.Git is { Dirty: true });

        project.Git.ShouldBe(new ProjectGit("main", repo.Git("rev-parse", "--short", "HEAD").Trim(), false));
        dirty.Git!.Branch.ShouldBe("main");
    }

    [Fact]
    public async Task Worktrees_need_a_git_repository()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        await client.AddProjectAsync(Sub(hub, "ohne-git"), null, Cancel);

        var list = await FailsAsync(() => client.ListWorktreesAsync("ohne-git", Cancel));
        var create = await FailsAsync(() => client.CreateWorktreeAsync(new WorktreeCreateParams("ohne-git", "a"), Cancel));
        var session = await FailsAsync(() => client.CreateSessionAsync(
            new SessionCreateParams("signal-abo", string.Empty, 80, 24, ProjectId: "ohne-git", Worktree: new WorktreeChoice("a")),
            Cancel));

        list.Code.ShouldBe(ErrorCodes.NoGit);
        create.Code.ShouldBe(ErrorCodes.NoGit);
        session.Code.ShouldBe(ErrorCodes.NoGit);
        hub.Ptys.Started.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_worktree_is_created_next_to_the_project_on_a_branch_of_the_hub()
    {
        TempRepo.Require();
        await using var hub = new HubFixture();
        using var repo = new TempRepo();
        var client = await hub.ConnectAsync();
        await client.AddProjectAsync(repo.Path, null, Cancel);

        var created = await client.CreateWorktreeAsync(new WorktreeCreateParams("projekt", "Profil Pflege"), Cancel);
        var listed = await client.ListWorktreesAsync("projekt", Cancel);

        created.Path.ShouldBe(Path.Combine(repo.Path + ".worktrees", "profil-pflege"));
        created.Branch.ShouldBe("tnn/profil-pflege");
        created.Head.ShouldBe(repo.Git("rev-parse", "--short=7", "HEAD").Trim());
        created.Main.ShouldBeFalse();
        created.Managed.ShouldBeTrue();
        created.Dirty.ShouldBeFalse();
        created.SessionIds.ShouldBeEmpty();
        File.Exists(Path.Combine(created.Path, "LIESMICH.md")).ShouldBeTrue();
        listed.Count.ShouldBe(2);
        listed[0].Main.ShouldBeTrue();
        listed[0].Managed.ShouldBeFalse();
        listed[0].Branch.ShouldBe("main");
        listed[1].Path.ShouldBe(created.Path);
        listed[1].Managed.ShouldBeTrue();
    }

    [Fact]
    public async Task A_worktree_goes_to_the_place_the_project_names_and_starts_from_the_named_base()
    {
        TempRepo.Require();
        await using var hub = new HubFixture();
        using var repo = new TempRepo();
        repo.Git("branch", "alt");
        File.WriteAllText(Path.Combine(repo.Path, "zwei.txt"), "x");
        repo.Git("add", "-A");
        repo.Git("commit", "-q", "-m", "Zwei");
        var client = await hub.ConnectAsync();
        await client.AddProjectAsync(repo.Path, null, Cancel);
        var root = Path.Combine(repo.Root, "anderswo");
        await client.UpdateProjectAsync(new ProjectUpdateParams("projekt", WorktreeRoot: root), Cancel);

        var created = await client.CreateWorktreeAsync(new WorktreeCreateParams("projekt", "von-alt", "alt"), Cancel);

        created.Path.ShouldBe(Path.Combine(root, "von-alt"));
        File.Exists(Path.Combine(created.Path, "zwei.txt")).ShouldBeFalse();
        created.Head.ShouldBe(repo.Git("rev-parse", "--short=7", "alt").Trim());
    }

    [Fact]
    public async Task Nothing_is_overwritten_when_folder_or_branch_exist_and_git_says_why()
    {
        TempRepo.Require();
        await using var hub = new HubFixture();
        using var repo = new TempRepo();
        var client = await hub.ConnectAsync();
        await client.AddProjectAsync(repo.Path, null, Cancel);
        await client.CreateWorktreeAsync(new WorktreeCreateParams("projekt", "a"), Cancel);
        repo.Git("branch", "tnn/b");

        var folder = await FailsAsync(() => client.CreateWorktreeAsync(new WorktreeCreateParams("projekt", "a"), Cancel));
        var branch = await FailsAsync(() => client.CreateWorktreeAsync(new WorktreeCreateParams("projekt", "b"), Cancel));
        var start = await FailsAsync(() => client.CreateWorktreeAsync(new WorktreeCreateParams("projekt", "c", "--force"), Cancel));

        folder.Code.ShouldBe(ErrorCodes.WorktreeFailed);
        folder.Message.ShouldContain("gibt es schon");
        branch.Code.ShouldBe(ErrorCodes.WorktreeFailed);
        branch.Data!.Value.GetProperty("detail").GetString()!.ShouldContain("tnn/b");
        start.Code.ShouldBe(ErrorCodes.InvalidParams);
        Directory.Exists(Path.Combine(repo.Path + ".worktrees", "b")).ShouldBeFalse();
    }

    [Fact]
    public async Task A_path_that_is_too_long_is_refused_before_git_runs()
    {
        TempRepo.Require();
        await using var hub = new HubFixture();
        using var repo = new TempRepo();
        var client = await hub.ConnectAsync();
        await client.AddProjectAsync(repo.Path, null, Cancel);
        var deep = Path.Combine(repo.Root, new string('t', 120), new string('u', 100));
        await client.UpdateProjectAsync(new ProjectUpdateParams("projekt", WorktreeRoot: deep), Cancel);

        var failure = await FailsAsync(() => client.CreateWorktreeAsync(new WorktreeCreateParams("projekt", "a"), Cancel));

        failure.Code.ShouldBe(ErrorCodes.WorktreeFailed);
        failure.Message.ShouldContain("240");
        repo.Git("branch", "--list", "tnn/a").Trim().ShouldBeEmpty();
    }

    [Fact]
    public async Task A_session_with_a_new_worktree_runs_in_it_and_the_worktree_lists_the_session()
    {
        TempRepo.Require();
        await using var hub = new HubFixture();
        using var repo = new TempRepo();
        var client = await hub.ConnectAsync();
        await client.AddProjectAsync(repo.Path, null, Cancel);

        var session = await client.CreateSessionAsync(
            new SessionCreateParams(
                "signal-abo", string.Empty, 80, 24, Title: "Quellen anzeigen", ProjectId: "projekt", Worktree: new WorktreeChoice()),
            Cancel);
        var worktrees = await client.ListWorktreesAsync("projekt", Cancel);

        var expected = Path.Combine(repo.Path + ".worktrees", "quellen-anzeigen");
        session.Worktree.ShouldBe(expected);
        session.Cwd.ShouldBe(expected);
        session.ProjectId.ShouldBe("projekt");
        hub.Ptys.Last.Start.Cwd.ShouldBe(expected);
        worktrees[0].SessionIds.ShouldBeEmpty();
        worktrees[1].SessionIds.ShouldBe([session.Id]);
        (await client.GetSessionAsync(session.Id, Cancel)).Worktree.ShouldBe(expected);
    }

    [Fact]
    public async Task Without_name_and_title_the_worktree_is_named_after_date_and_session()
    {
        TempRepo.Require();
        await using var hub = new HubFixture();
        using var repo = new TempRepo();
        var client = await hub.ConnectAsync();
        await client.AddProjectAsync(repo.Path, null, Cancel);

        var session = await client.CreateSessionAsync(
            new SessionCreateParams("signal-abo", string.Empty, 80, 24, ProjectId: "projekt", Worktree: new WorktreeChoice()),
            Cancel);

        var date = hub.Time.GetUtcNow().UtcDateTime.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture);
        Path.GetFileName(session.Worktree).ShouldBe($"{date}-{session.Id[^4..].ToLowerInvariant()}");
    }

    [Fact]
    public async Task A_session_can_start_in_an_existing_worktree_of_the_project_and_nowhere_else()
    {
        TempRepo.Require();
        await using var hub = new HubFixture();
        using var repo = new TempRepo();
        var client = await hub.ConnectAsync();
        await client.AddProjectAsync(repo.Path, null, Cancel);
        var worktree = await client.CreateWorktreeAsync(new WorktreeCreateParams("projekt", "a"), Cancel);

        var session = await client.CreateSessionAsync(
            new SessionCreateParams(
                "signal-abo", string.Empty, 80, 24, ProjectId: "projekt", Worktree: new WorktreeChoice(Path: worktree.Path)),
            Cancel);
        var foreign = await FailsAsync(() => client.CreateSessionAsync(
            new SessionCreateParams(
                "signal-abo", string.Empty, 80, 24, ProjectId: "projekt", Worktree: new WorktreeChoice(Path: hub.DataDir)),
            Cancel));
        var outside = await FailsAsync(() => client.CreateSessionAsync(
            new SessionCreateParams(
                "signal-abo", hub.DataDir, 80, 24, ProjectId: "projekt", Worktree: new WorktreeChoice(Path: worktree.Path)),
            Cancel));

        session.Worktree.ShouldBe(worktree.Path);
        session.Cwd.ShouldBe(worktree.Path);
        foreign.Code.ShouldBe(ErrorCodes.WorktreeFailed);
        outside.Code.ShouldBe(ErrorCodes.InvalidParams);
    }

    [Fact]
    public async Task A_worktree_without_a_project_is_refused()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        var failure = await FailsAsync(() => client.CreateSessionAsync(
            new SessionCreateParams("signal-abo", hub.DataDir, 80, 24, Worktree: new WorktreeChoice("a")), Cancel));

        failure.Code.ShouldBe(ErrorCodes.InvalidParams);
        hub.Ptys.Started.ShouldBeEmpty();
    }

    [Fact]
    public async Task When_the_cli_does_not_start_the_worktree_stays_and_the_error_names_it()
    {
        TempRepo.Require();
        await using var hub = new HubFixture();
        using var repo = new TempRepo();
        var client = await hub.ConnectAsync();
        await client.AddProjectAsync(repo.Path, null, Cancel);
        hub.Ptys.FailWith = "Zugriff verweigert";

        var failure = await FailsAsync(() => client.CreateSessionAsync(
            new SessionCreateParams("signal-abo", string.Empty, 80, 24, ProjectId: "projekt", Worktree: new WorktreeChoice("bleibt")),
            Cancel));

        var path = Path.Combine(repo.Path + ".worktrees", "bleibt");
        failure.Code.ShouldBe(ErrorCodes.LaunchFailed);
        failure.Message.ShouldContain(path);
        failure.Message.ShouldContain("bleibt stehen");
        Directory.Exists(path).ShouldBeTrue();
        (await client.ListSessionsAsync(includeEnded: true, Cancel)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_worktree_is_never_removed_on_its_own_when_its_session_ends_or_is_removed()
    {
        TempRepo.Require();
        await using var hub = new HubFixture();
        using var repo = new TempRepo();
        var client = await hub.ConnectAsync();
        await client.AddProjectAsync(repo.Path, null, Cancel);
        var session = await client.CreateSessionAsync(
            new SessionCreateParams("signal-abo", string.Empty, 80, 24, ProjectId: "projekt", Worktree: new WorktreeChoice("a")),
            Cancel);

        hub.Ptys.Last.Exit(0);
        await hub.Notifications.WaitForSessionAsync(s => s.Id == session.Id && s.State == SessionState.Exited);
        await client.RemoveAsync(session.Id, Cancel);

        Directory.Exists(session.Worktree).ShouldBeTrue();
        (await client.ListWorktreesAsync("projekt", Cancel)).Count.ShouldBe(2);
    }

    [Fact]
    public async Task Removing_a_worktree_needs_no_session_in_it_and_keeps_the_branch()
    {
        TempRepo.Require();
        await using var hub = new HubFixture();
        using var repo = new TempRepo();
        var client = await hub.ConnectAsync();
        await client.AddProjectAsync(repo.Path, null, Cancel);
        var session = await client.CreateSessionAsync(
            new SessionCreateParams("signal-abo", string.Empty, 80, 24, ProjectId: "projekt", Worktree: new WorktreeChoice("a")),
            Cancel);
        var path = session.Worktree!;

        var busy = await FailsAsync(() => client.RemoveWorktreeAsync(new WorktreeRemoveParams("projekt", path), Cancel));
        hub.Ptys.Last.Exit(0);
        await hub.Notifications.WaitForSessionAsync(s => s.Id == session.Id && s.State == SessionState.Exited);
        await client.RemoveWorktreeAsync(new WorktreeRemoveParams("projekt", path), Cancel);

        busy.Code.ShouldBe(ErrorCodes.WorktreeFailed);
        busy.Message.ShouldContain(session.Id);
        Directory.Exists(path).ShouldBeFalse();
        (await client.ListWorktreesAsync("projekt", Cancel)).Count.ShouldBe(1);
        repo.Git("branch", "--list", "tnn/a").ShouldContain("tnn/a");
    }

    [Fact]
    public async Task Unsaved_changes_block_the_removal_and_are_named_until_force_is_given()
    {
        TempRepo.Require();
        await using var hub = new HubFixture();
        using var repo = new TempRepo();
        var client = await hub.ConnectAsync();
        await client.AddProjectAsync(repo.Path, null, Cancel);
        var worktree = await client.CreateWorktreeAsync(new WorktreeCreateParams("projekt", "a"), Cancel);
        File.WriteAllText(Path.Combine(worktree.Path, "neu.txt"), "x");

        var refused = await FailsAsync(() => client.RemoveWorktreeAsync(new WorktreeRemoveParams("projekt", worktree.Path), Cancel));
        var listed = await client.ListWorktreesAsync("projekt", Cancel);
        await client.RemoveWorktreeAsync(new WorktreeRemoveParams("projekt", worktree.Path, Force: true), Cancel);

        refused.Code.ShouldBe(ErrorCodes.WorktreeFailed);
        refused.Data!.Value.GetProperty("files").EnumerateArray().Select(f => f.GetString()).ShouldBe(["neu.txt"]);
        listed[1].Dirty.ShouldBeTrue();
        Directory.Exists(worktree.Path).ShouldBeFalse();
    }

    [Fact]
    public async Task The_hub_removes_neither_the_main_folder_nor_a_worktree_it_did_not_create()
    {
        TempRepo.Require();
        await using var hub = new HubFixture();
        using var repo = new TempRepo();
        var client = await hub.ConnectAsync();
        await client.AddProjectAsync(repo.Path, null, Cancel);
        var foreign = Path.Combine(repo.Root, "fremd");
        repo.Git("worktree", "add", "-q", "-b", "fremd", foreign);

        var main = await FailsAsync(() => client.RemoveWorktreeAsync(new WorktreeRemoveParams("projekt", repo.Path, Force: true), Cancel));
        var other = await FailsAsync(() => client.RemoveWorktreeAsync(new WorktreeRemoveParams("projekt", foreign, Force: true), Cancel));
        var unknown = await FailsAsync(() => client.RemoveWorktreeAsync(new WorktreeRemoveParams("projekt", hub.DataDir), Cancel));
        var listed = await client.ListWorktreesAsync("projekt", Cancel);

        main.Code.ShouldBe(ErrorCodes.WorktreeFailed);
        other.Code.ShouldBe(ErrorCodes.WorktreeFailed);
        other.Message.ShouldContain("Nicht vom Hub angelegt");
        unknown.Code.ShouldBe(ErrorCodes.WorktreeFailed);
        Directory.Exists(repo.Path).ShouldBeTrue();
        Directory.Exists(foreign).ShouldBeTrue();
        listed.Count.ShouldBe(2);
        listed[1].Managed.ShouldBeFalse();
    }

    [Fact]
    public async Task What_the_hub_created_stays_its_own_across_a_restart_and_after_the_project_was_removed()
    {
        TempRepo.Require();
        var dataDir = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        using var repo = new TempRepo();
        try
        {
            await using (var first = new HubFixture(dataDir))
            {
                var client = await first.ConnectAsync();
                await client.AddProjectAsync(repo.Path, null, Cancel);
                await client.CreateWorktreeAsync(new WorktreeCreateParams("projekt", "a"), Cancel);
                await client.RemoveProjectAsync("projekt", Cancel);
            }

            await using var second = new HubFixture(dataDir);
            var again = await second.ConnectAsync();
            await again.AddProjectAsync(repo.Path, "Wieder da", Cancel);

            var listed = await again.ListWorktreesAsync("wieder-da", Cancel);

            listed.Count.ShouldBe(2);
            listed[1].Managed.ShouldBeTrue();
        }
        finally
        {
            try
            {
                Directory.Delete(dataDir, recursive: true);
            }
            catch (IOException)
            {
                // SQLite gibt die Datei unter Windows manchmal erst später frei.
            }
        }
    }

    [Fact]
    public async Task A_resumed_session_keeps_its_worktree_and_cannot_resume_when_the_worktree_is_gone()
    {
        TempRepo.Require();
        await using var hub = new HubFixture();
        using var repo = new TempRepo();
        var client = await hub.ConnectAsync();
        await client.AddProjectAsync(repo.Path, null, Cancel);
        var session = await client.CreateSessionAsync(
            new SessionCreateParams("signal-abo", string.Empty, 80, 24, ProjectId: "projekt", Worktree: new WorktreeChoice("a")),
            Cancel);
        var token = hub.Ptys.Last.Start.Environment["TIRNANOG_TOKEN"]!;
        using var payload = JsonDocument.Parse("""{ "session": "cli-77" }""");
        await client.ReportSignalAsync(new SignalReportParams(session.Id, token, "idle", payload.RootElement.Clone()), Cancel);
        hub.Ptys.Last.Exit(0);
        await hub.Notifications.WaitForSessionAsync(s => s.Id == session.Id && s.State == SessionState.Exited);

        var resumed = await client.ResumeAsync(session.Id, 80, 24, Cancel);
        hub.Ptys.Last.Exit(0);
        await hub.Notifications.WaitForSessionAsync(s => s.Id == resumed.Id && s.State == SessionState.Exited);
        await client.RemoveWorktreeAsync(new WorktreeRemoveParams("projekt", session.Worktree!), Cancel);
        var failure = await FailsAsync(() => client.ResumeAsync(session.Id, 80, 24, Cancel));

        resumed.Worktree.ShouldBe(session.Worktree);
        resumed.Cwd.ShouldBe(session.Worktree);
        resumed.ProjectId.ShouldBe("projekt");
        failure.Code.ShouldBe(ErrorCodes.FolderMissing);
        failure.Message.ShouldContain("Worktree");
    }
}
