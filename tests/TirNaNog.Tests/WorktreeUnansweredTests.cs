using System.Text.Json;
using TirNaNog.Core;
using TirNaNog.Dienst;
using TirNaNog.Protocol;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests dafür, was ein Worktree-Befehl sagt, wenn git ihm nicht antwortet (Plan 0006, Punkte 55 und 59;
/// Vertrag 0004, N54): <c>-32020</c> statt „kein Repo", das Projekt sagt es mit <c>gitUnanswered</c>, und der
/// Dienst liest mit dem nächsten Takt neu. Über die echte Pipe mit dem echten Client; an der Stelle von git
/// steht ein Skript.
/// </summary>
public sealed class WorktreeUnansweredTests
{
    private const string SilentLine = "der Git-Stand ließ sich nicht lesen";

    private static readonly ProjectGit Main = new("main", "abc1234", true);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static async Task<RpcException> FailsAsync(Func<Task> call) => await Should.ThrowAsync<RpcException>(call);

    /// <summary>
    /// Vor jedem der vier Befehle stehen bis zu zwei Fragen an git: ob der Ordner ein Arbeitsbaum ist, und die
    /// Liste der Worktrees. Bleibt eine ohne Antwort, hieß das vor dem Nachtrag „Kein Git-Repo, oder git fehlt".
    /// </summary>
    [Theory]
    [InlineData("list", false)]
    [InlineData("list", true)]
    [InlineData("create", false)]
    [InlineData("remove", false)]
    [InlineData("remove", true)]
    [InlineData("session", false)]
    public async Task A_worktree_command_git_does_not_answer_says_so_and_changes_nothing(string command, bool atTheList)
    {
        using var fake = new FakeGit();
        await using var hub = new HubFixture(git: new Git(fake.Program, Limits.Silence));
        var client = await hub.ConnectAsync();
        var (folder, worktree) = await WorktreeAsync(hub, client, fake);

        fake.SilentAt(atTheList ? GitCommands.WorktreeList : GitCommands.InsideWorkTree, true);
        var failed = await FailsAsync(() => RunAsync(client, command, worktree.Path));

        ErrorCodes.GitUnanswered.ShouldBe(-32020);
        failed.Code.ShouldBe(ErrorCodes.GitUnanswered);
        failed.Message.ShouldBe($"git antwortet nicht: {folder}");

        // Angelegt ist nur der Worktree von vorhin, entfernt ist keiner, und eine Sitzung gibt es nicht.
        fake.CallsOf("worktree add").Count.ShouldBe(1);
        fake.CallsOf("worktree remove").ShouldBeEmpty();
        Directory.Exists(Path.Combine(folder + ProjectManager.WorktreeSuffix, "b")).ShouldBeFalse();
        hub.Ptys.Started.ShouldBeEmpty();
    }

    /// <summary>„Kein Repo" und eine Liste, die mit einem Fehler endet, sind Antworten: sie bleiben <c>-32008</c>.</summary>
    [Fact]
    public async Task A_git_that_answers_no_is_still_no_repository()
    {
        using var fake = new FakeGit();
        await using var hub = new HubFixture(git: new Git(fake.Program, Limits.Answer));
        var client = await hub.ConnectAsync();
        await WorktreeAsync(hub, client, fake);

        fake.FailingAt(GitCommands.WorktreeList, true);
        var noList = await FailsAsync(() => client.ListWorktreesAsync("projekt", Cancel));
        fake.FailingAt(GitCommands.WorktreeList, false);
        fake.NoRepository(true);
        var noRepository = await FailsAsync(() => client.ListWorktreesAsync("projekt", Cancel));

        noList.Code.ShouldBe(ErrorCodes.NoGit);
        noRepository.Code.ShouldBe(ErrorCodes.NoGit);
        noRepository.Message.ShouldStartWith("Kein Git-Repo, oder git fehlt: ");
        Flags(hub, "projekt").ShouldNotContain(true);
    }

    [Fact]
    public async Task A_git_that_is_missing_is_still_no_repository()
    {
        var missing = Path.Combine(Path.GetTempPath(), "tirnanog-gibt-es-nicht-" + Guid.NewGuid().ToString("n"), "git");
        await using var hub = new HubFixture(git: new Git(missing, Limits.Answer));
        var client = await hub.ConnectAsync();
        await client.AddProjectAsync(Directory.CreateDirectory(Path.Combine(hub.DataDir, "projekt")).FullName, null, Cancel);

        var failed = await FailsAsync(() => client.ListWorktreesAsync("projekt", Cancel));

        failed.Code.ShouldBe(ErrorCodes.NoGit);
        (await client.ListProjectsAsync(Cancel)).Single().GitUnanswered.ShouldBeFalse();
    }

    /// <summary>
    /// Hier schweigt nur die Liste der Worktrees. Nach ihr fragt allein der Befehl, der Takt nie: sagt das
    /// Projekt „ohne Antwort", dann hat es der Befehl gesagt.
    /// </summary>
    [Fact]
    public async Task The_project_is_told_as_unanswered_before_the_error_comes_back_and_keeps_its_git_state()
    {
        using var fake = new FakeGit();
        await using var hub = new HubFixture(git: new Git(fake.Program, Limits.Silence));
        var client = await hub.ConnectAsync();
        await WorktreeAsync(hub, client, fake);
        var before = Notified(hub, "projekt").Count;

        fake.SilentAt(GitCommands.WorktreeList, true);
        await FailsAsync(() => client.ListWorktreesAsync("projekt", Cancel));
        var told = Notified(hub, "projekt").Skip(before).ToList();

        // Die Mitteilung ist schon da, wenn der Fehler zurückkommt, und der Git-Stand ist der von vorher.
        told.ShouldNotBeEmpty();
        told[0].GitUnanswered.ShouldBeTrue();
        told[0].Git.ShouldBe(Main);
    }

    /// <summary>
    /// Die Uhr des Dienstes steht in diesem Test: gelesen wird, weil der Befehl das Projekt markiert hat, nicht
    /// weil dreißig Sekunden um sind. Der Takt fragt nicht nach der Liste und bekommt seine Antwort sofort.
    /// </summary>
    [Fact]
    public async Task After_such_a_command_the_next_tick_reads_again_and_tells_that_git_answers()
    {
        using var fake = new FakeGit();
        await using var hub = new HubFixture(git: new Git(fake.Program, Limits.Silence));
        var client = await hub.ConnectAsync();
        await WorktreeAsync(hub, client, fake);
        var before = Notified(hub, "projekt").Count;

        fake.SilentAt(GitCommands.WorktreeList, true);
        await FailsAsync(() => client.ListWorktreesAsync("projekt", Cancel));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(Limits.Answer);
        while (Flags(hub, "projekt").Skip(before).LastOrDefault(true))
        {
            await hub.Hub.Projects.Tick(clientConnected: true);
            await Task.Delay(20, timeout.Token);
        }

        Flags(hub, "projekt").Skip(before).ShouldBe([true, false]);
    }

    /// <summary>Hier schweigt alles: auch der Takt bekommt keine Antwort, und das Projekt bleibt „ohne Antwort".</summary>
    [Fact]
    public async Task Two_commands_in_one_silence_are_one_line_in_the_log_and_one_message()
    {
        using var fake = new FakeGit();
        await using var hub = new HubFixture(git: new Git(fake.Program, Limits.Silence));
        var client = await hub.ConnectAsync();
        await WorktreeAsync(hub, client, fake);
        var lines = SilentLines(hub).Count;
        var before = Notified(hub, "projekt").Count;

        fake.Silent(true);
        await FailsAsync(() => client.ListWorktreesAsync("projekt", Cancel));
        await FailsAsync(() => client.ListWorktreesAsync("projekt", Cancel));

        (SilentLines(hub).Count - lines).ShouldBe(1);
        Flags(hub, "projekt").Skip(before).ShouldBe([true]);
    }

    private static Task RunAsync(HubClient client, string command, string worktree) => command switch
    {
        "list" => client.ListWorktreesAsync("projekt", Cancel),
        "create" => client.CreateWorktreeAsync(new WorktreeCreateParams("projekt", "b"), Cancel),
        "remove" => client.RemoveWorktreeAsync(new WorktreeRemoveParams("projekt", worktree), Cancel),
        "session" => client.CreateSessionAsync(
            new SessionCreateParams("signal-abo", string.Empty, 80, 24, ProjectId: "projekt", Worktree: new WorktreeChoice("b")),
            Cancel),
        _ => throw new ArgumentOutOfRangeException(nameof(command)),
    };

    /// <summary>
    /// Ein Projekt, dessen Git-Stand der Dienst kennt, mit einem Worktree, den der Hub angelegt hat und den
    /// <c>worktree list</c> nennt. Die Frist dieser Tests ist die kurze; läuft sie auf einem langsamen Rechner
    /// schon beim Anlegen ab, liest der Dienst den Stand mit dem nächsten Takt.
    /// </summary>
    private static async Task<(string Folder, Worktree Worktree)> WorktreeAsync(HubFixture hub, HubClient client, FakeGit fake)
    {
        var folder = Directory.CreateDirectory(Path.Combine(hub.DataDir, "projekt")).FullName;
        var added = await client.AddProjectAsync(folder, null, Cancel);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(Limits.Answer);
        while (added.Git is null || added.GitUnanswered)
        {
            hub.Time.Advance(TimeSpan.FromSeconds(31));
            await hub.Hub.Projects.Tick(clientConnected: true);
            await Task.Delay(20, timeout.Token);
            added = (await client.ListProjectsAsync(Cancel)).Single();
        }

        var worktree = await client.CreateWorktreeAsync(new WorktreeCreateParams("projekt", "a"), Cancel);
        fake.Worktrees(folder, worktree.Path);
        return (folder, worktree);
    }

    /// <summary>Die Zeilen im Protokoll des Dienstes, die sagen, dass git nicht geantwortet hat.</summary>
    private static List<string> SilentLines(HubFixture hub)
    {
        var file = Path.Combine(hub.DataDir, "logs", "dienst.log");
        return File.Exists(file)
            ? [.. File.ReadAllLines(file).Where(line => line.Contains(SilentLine, StringComparison.Ordinal))]
            : [];
    }

    /// <summary>Was der Dienst für das Projekt mitgeteilt hat, in seiner Reihenfolge.</summary>
    private static List<Project> Notified(HubFixture hub, string projectId) =>
        [.. hub.Notifications.All
            .Where(n => n.Method == Methods.ProjectChanged)
            .Select(n => n.Params?.Deserialize(ProtocolJson.Default.Project))
            .Where(p => p?.Id == projectId)
            .Select(p => p!)];

    /// <summary>Ob git zuletzt nicht geantwortet hat, je Mitteilung für das Projekt.</summary>
    private static List<bool> Flags(HubFixture hub, string projectId) =>
        [.. Notified(hub, projectId).Select(project => project.GitUnanswered)];
}
